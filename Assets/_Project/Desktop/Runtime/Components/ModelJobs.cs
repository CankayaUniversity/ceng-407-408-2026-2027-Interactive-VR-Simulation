using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Things Claude models in the background while the user goes on working: one at a time, the others wait in line.
    // A finished one goes into the library; the host puts it into the scene it was asked for.
    public sealed class ModelJobs : IDisposable
    {
        public const int MaximumOpen = 8;
        // The engine's last lines can arrive a moment after its process has ended.
        const float LastLines = 1.5f;

        // Starts the engine; its output lines and its exit code come back through the queues.
        public delegate Process Runner(string arguments, ConcurrentQueue<string> lines, ConcurrentQueue<int> exits);

        readonly Runner run;
        readonly Action<Process> stop;
        readonly Func<string> library;
        readonly Func<PikoLanguage> language;
        readonly List<ModelJob> jobs = new List<ModelJob>();
        readonly CancellationTokenSource closing = new CancellationTokenSource();
        ConcurrentQueue<string> lines;
        ConcurrentQueue<int> exits;
        Process process;
        ModelJob working;
        string requestFile;
        int? exitCode;
        float exitedAt;
        bool keeping;

        public ModelJobs(Runner run, Action<Process> stop, Func<PikoLanguage> language, Func<string> library = null)
        {
            this.run = run ?? throw new ArgumentNullException(nameof(run));
            this.stop = stop; this.language = language ?? (() => PikoLanguage.English);
            this.library = library ?? (() => StudioPaths.Library);
        }

        // Newest first.
        public IReadOnlyList<ModelJob> Jobs => jobs;
        public bool Busy => working != null;
        public event Action Changed;
        // The model is in the library.
        public event Action<ModelJob> Ready;

        // Null when there is nothing to make or too many are waiting.
        public ModelJob Add(string request, IReadOnlyList<string> photos)
        {
            if (!SceneEngine.CanRevise(request, photos?.Count ?? 0) || (photos?.Count ?? 0) > SceneEngine.MaxRevisePhotos ||
                jobs.Count(j => j.Open) >= MaximumOpen) return null;
            var job = new ModelJob(request, photos?.ToArray());
            jobs.Insert(0, job);
            Next();
            Changed?.Invoke();
            return job;
        }

        public void Cancel(ModelJob job)
        {
            if (job == null || !job.Open || (job == working && keeping)) return;
            job.State = ModelJobState.Cancelled;
            if (job == working) { End(); Next(); }
            Changed?.Invoke();
        }

        // Takes a finished, failed or cancelled one off the list; a model stays in the library.
        public void Dismiss(ModelJob job)
        {
            if (job != null && !job.Open && jobs.Remove(job)) Changed?.Invoke();
        }

        // Every frame: the engine's lines arrive on another thread.
        public void Update()
        {
            if (working == null || keeping) return;
            bool changed = false;
            while (lines.TryDequeue(out var line)) { working.Apply(line); changed = true; }
            if (exitCode == null && exits.TryDequeue(out var code)) { exitCode = code; exitedAt = Time.realtimeSinceStartup; }
            if (exitCode != null && (working.ModelFile != null || !working.Open || Time.realtimeSinceStartup - exitedAt > LastLines))
            {
                working.Exited(exitCode.Value); changed = true;
                if (working.Open) Keep(working);
                else { End(); Next(); }
            }
            if (changed) Changed?.Invoke();
        }

        async void Keep(ModelJob job)
        {
            keeping = true;
            try
            {
                var folder = library();
                job.Item = LibraryIndex.Add(folder, job.ModelFile, job.Item);
                await LibraryExport.SavePicture(folder, job.Item, null, closing.Token);
                job.State = ModelJobState.Done;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { job.State = ModelJobState.Failed; job.Message = error.Message; }
            finally { keeping = false; }
            End(); Next();
            Changed?.Invoke();
            if (job.State == ModelJobState.Done) Ready?.Invoke(job);
        }

        void Next()
        {
            if (working != null || closing.IsCancellationRequested) return;
            var job = jobs.LastOrDefault(j => j.State == ModelJobState.Waiting);
            if (job == null) return;
            working = job; job.State = ModelJobState.Working; exitCode = null;
            // New queues: a stopped engine's last lines must not reach the next job.
            lines = new ConcurrentQueue<string>(); exits = new ConcurrentQueue<int>();
            try
            {
                requestFile = Path.Combine(Path.GetTempPath(), "workplace-model-request-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(requestFile, job.Request, new UTF8Encoding(false));
                process = run(SceneEngine.ModelArguments(requestFile, job.Photos, language() == PikoLanguage.Turkish ? "tr" : "en"), lines, exits);
            }
            catch (Exception error)
            {
                job.State = ModelJobState.Failed; job.Message = error.Message;
                End(); Next();
            }
        }

        void End()
        {
            if (process != null) { stop?.Invoke(process); process = null; }
            try { if (requestFile != null) File.Delete(requestFile); } catch (IOException) { }
            requestFile = null; working = null; exitCode = null;
        }

        public void Dispose()
        {
            if (closing.IsCancellationRequested) return;
            closing.Cancel();
            End();
        }
    }
}
