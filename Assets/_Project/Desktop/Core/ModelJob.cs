using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace WorkplaceStudio.Core
{
    public enum ModelJobState { Waiting, Working, Done, Failed, Cancelled }

    // One thing Claude models from words or pictures, built from the engine's output lines.
    public sealed class ModelJob
    {
        public readonly string Request;
        public readonly IReadOnlyList<string> Photos;
        public ModelJobState State = ModelJobState.Waiting;
        // What Claude says while it works; why it stopped when it failed.
        public string Message = "";
        public double Progress;
        // The newest picture of the model: four views on one sheet.
        public string Picture;
        public int Rounds;
        public string ModelFile;
        // The library entry: written from the engine's result, replaced by the stored one when the model is in the library.
        public LibraryItem Item;

        public ModelJob(string request, IReadOnlyList<string> photos)
        {
            Request = (request ?? "").Trim();
            Photos = photos ?? Array.Empty<string>();
        }

        public bool Open => State == ModelJobState.Waiting || State == ModelJobState.Working;

        // Applies one output line; a line that is no event is the engine's own chatter.
        public void Apply(string line)
        {
            JObject e;
            try { e = JObject.Parse(line); }
            catch (Exception) { return; }
            switch ((string)e["type"])
            {
                case "progress": Progress = Math.Max(Progress, Math.Min(1, (double?)e["value"] ?? 0)); break;
                case "voice": Say((string)e["text"]); break;
                case "stage_shot": Rounds++; Picture = (string)e["path"] ?? Picture; Say((string)e["voice"]); break;
                case "error": Message = (string)e["message"] ?? "The scene engine stopped."; State = ModelJobState.Failed; break;
                case "result":
                    ModelFile = (string)e["model"]; Picture = (string)e["preview"] ?? Picture; Progress = 1;
                    Item = new LibraryItem
                    {
                        kind = LibraryIndex.Created, equipmentKind = DeviceLibrary.ModelKind, title = Read(e["title"], 100),
                        description = Read(e["description"], LibraryIndex.MaximumDescription), mount = Mount((string)e["mount"]),
                    };
                    break;
            }
        }

        // The process ended: without a result it failed even if it printed no error.
        public void Exited(int code)
        {
            if (State != ModelJobState.Working || ModelFile != null) return;
            State = ModelJobState.Failed;
            Message = "Claude stopped before the model was ready (code " + code + ").";
        }

        void Say(string text) { if (!string.IsNullOrWhiteSpace(text)) Message = text.Trim(); }

        static LocalText Read(JToken token, int limit)
        {
            string Clip(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim().Length <= limit ? text.Trim() : text.Trim().Substring(0, limit - 1) + "…";
            string en = Clip((string)token?["en"]), tr = Clip((string)token?["tr"]);
            return en == null && tr == null ? null : new LocalText { en = en ?? tr, tr = tr };
        }

        static DeviceMount Mount(string name) => name == "wall" ? DeviceMount.Wall : name == "floor" ? DeviceMount.Floor : DeviceMount.FloorOrWall;
    }
}
