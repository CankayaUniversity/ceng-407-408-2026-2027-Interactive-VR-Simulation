using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The electronics bench: power supplies and oscilloscopes that belong to the room's model.
    public sealed class BenchPack : IContentPack
    {
        sealed class NoRules : IStepRules
        {
            public string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals) => null;
            public void Reset() { }
        }
        public string Id => "bench";
        public bool AppliesTo(LoadedScene scene) => scene?.Equipment != null && scene.Equipment.Definitions.Any(d => BenchDevices.Is(d.kind));
        public IEnumerable<LibraryItem> Items => Enumerable.Empty<LibraryItem>();
        public IEnumerable<StepAction> Actions => BenchDevices.Steps;
        public IStepRules Rules => new NoRules();
        public void Build(SceneContext context) { }
        public Training DefaultTraining(TrainingProject project) => null;
        public bool Recognizes(Transform node, out string equipmentKind) { equipmentKind = null; return false; }
    }
}
