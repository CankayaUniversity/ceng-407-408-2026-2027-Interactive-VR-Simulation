using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The takeoff cockpit: its checklist actions, the late-pull rule and the rig that moves its controls.
    public sealed class CockpitPack : IContentPack
    {
        public string Id => "cockpit";
        public bool AppliesTo(LoadedScene scene) => CockpitRig.Recognizes(scene);
        public IEnumerable<LibraryItem> Items => Enumerable.Empty<LibraryItem>();
        public IEnumerable<StepAction> Actions => CockpitActions.All;
        public IStepRules Rules => new CockpitRules();
        // An unusual cockpit must not stop the scene from opening: TryCreate returns null and it stays a plain model.
        public void Build(SceneContext context)
        {
            if (context.Scene.Cockpit == null) context.Scene.Cockpit = CockpitRig.TryCreate(context.Scene);
        }
        public Training DefaultTraining(TrainingProject project) => CockpitTraining.Default();
        public bool Recognizes(Transform node, out string equipmentKind)
        {
            equipmentKind = null;
            if (node == null) return false;
            var rig = node.GetComponentInParent<CockpitRig>(true);
            if (rig == null || !rig.AircraftRoots.Any(root => root != null && (node == root || node.IsChildOf(root)))) return false;
            equipmentKind = CockpitChecklist.Kind;
            return true;
        }
    }
}
