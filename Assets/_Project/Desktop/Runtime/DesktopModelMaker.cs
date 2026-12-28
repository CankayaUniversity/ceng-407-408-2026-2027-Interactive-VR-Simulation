using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Models Claude makes for the open scene: the library's Create tab asks for one, and when it is ready it is put
    // where the user was looking at that moment.
    public sealed partial class DesktopBootstrap
    {
        ModelJobs modelJobs;
        // Where a model belongs: the scene it was asked in and the view there, in the room's own space.
        readonly Dictionary<ModelJob, (string Scene, Ray Look)> modelPlaces = new Dictionary<ModelJob, (string, Ray)>();
        bool puttingModel;

        internal ModelJobs Models => modelJobs ??= new ModelJobs(
            (arguments, lines, exits) => RunEngine(SceneEngineRoot() ?? throw new InvalidOperationException(CreateWindow.NoEngine), arguments, lines, exits),
            StopEngine, () => TrainingLanguage);

        // Lets the tour or tests inject a fake runner without starting the real engine.
        internal ModelJobs UseModelJobs(ModelJobs replacement)
        {
            var previous = modelJobs;
            modelJobs = replacement;
            modelPlaces.Clear();
            return previous;
        }

        // Null when there is nothing to make or too many are waiting.
        internal ModelJob MakeModel(string request, IReadOnlyList<string> photos)
        {
            var job = Models.Add(request, photos);
            if (job == null || project == null || environment?.Root == null) return job;
            var room = environment.Root.transform; var eye = navigation.View.transform;
            modelPlaces[job] = (project.id, new Ray(room.InverseTransformPoint(eye.position), room.InverseTransformDirection(eye.forward)));
            return job;
        }

        void UpdateModels()
        {
            modelJobs?.Update();
            if (modelPlaces.Count == 0 || puttingModel || project == null) return;
            foreach (var job in modelPlaces.Keys.ToList())
            {
                if (job.State == ModelJobState.Failed || job.State == ModelJobState.Cancelled) { modelPlaces.Remove(job); continue; }
                // Asked in another scene: it waits until that scene is open in the editor again; it is in the library anyway.
                if (job.State != ModelJobState.Done || modelPlaces[job].Scene != project.id) continue;
                if (!((ILibraryHost)this).CanPlace || libraryPlacer == null || libraryPlacer.Active || placing || modal != null) continue;
                PutModel(job, modelPlaces[job].Look);
                return;
            }
        }

        async void PutModel(ModelJob job, Ray look)
        {
            puttingModel = true;
            modelPlaces.Remove(job);
            try
            {
                var placed = await libraryPlacer.PlaceAt(job.Item, look);
                if (destroyed) return;
                Message(placed != null ? placed.title + " is ready and in the scene. Move it where you want it, then save."
                    : job.Item.title.In(TrainingLanguage) + " is in your library. Place it from there.");
            }
            catch (Exception error) { if (!destroyed) Message(error.Message); }
            finally { puttingModel = false; }
        }
    }
}
