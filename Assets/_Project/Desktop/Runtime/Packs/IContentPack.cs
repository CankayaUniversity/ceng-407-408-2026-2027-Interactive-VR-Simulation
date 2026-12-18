using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Scene-specific code lives in a pack: the devices, step actions and rules of one kind of room.
    public interface IContentPack
    {
        string Id { get; }
        bool AppliesTo(LoadedScene scene);
        // Parts this pack offers the shared library (empty until the library lands).
        IEnumerable<LibraryItem> Items { get; }
        IEnumerable<StepAction> Actions { get; }
        // A new rule set on every get: rules are stateful, so each session builds its own.
        IStepRules Rules { get; }
        // Runs once when a scene this pack applies to opens.
        void Build(SceneContext context);
        // The training a scene of this pack starts with, or null.
        Training DefaultTraining(TrainingProject project);
        // True when the node is a part this pack knows; equipmentKind is the kind of device it belongs to.
        bool Recognizes(Transform node, out string equipmentKind);
    }
}
