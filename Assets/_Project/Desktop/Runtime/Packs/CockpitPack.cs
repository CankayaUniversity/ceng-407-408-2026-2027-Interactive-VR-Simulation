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
        public void Build(SceneContext context) => context.Scene.Cockpit = CockpitRig.TryCreate(context.Scene);
        public Training DefaultTraining(TrainingProject project) => CockpitTraining.Default();
        public bool Recognizes(Transform node, out string equipmentKind)
        {
            equipmentKind = node != null && CockpitChecklist.ControlFor(node.name) != null ? "cockpit" : null;
            return equipmentKind != null;
        }
    }
}
