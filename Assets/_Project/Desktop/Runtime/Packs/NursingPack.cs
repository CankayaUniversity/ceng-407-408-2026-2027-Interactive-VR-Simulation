using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The nursing skills room: patient devices, hand hygiene, the sunny window.
    public sealed class NursingPack : IContentPack
    {
        public const float WalkSpeed = DesktopNavigation.DefaultWalkSpeed;
        const string RoomNode = "NR_Bed";
        // The room the catalogue ships; the device library takes its bed, monitor, pump and nurse call from its model.
        const string ShippedRoom = "nursing-skills-room";

        public string Id => "nursing";
        public bool AppliesTo(LoadedScene scene) => scene != null && scene.Nodes.ContainsKey(RoomNode);
        // True when the model has the room's bed once; used before the LoadedScene exists (room repairs).
        internal static bool IsRoom(Transform modelRoot) => modelRoot.GetComponentsInChildren<Transform>(true).Count(t => t.name == RoomNode) == 1;
        public IEnumerable<LibraryItem> Items => DeviceLibrary.All.Select(d => new LibraryItem
        {
            id = d.Kind, kind = "builtin", equipmentKind = d.Kind, title = new LocalText { en = d.Title }, mount = d.Mount
        });
        public IEnumerable<StepAction> Actions => NursingActions.All;
        public IStepRules Rules => new NursingRules();

        // Lighting; the repairs run in LocalSceneLoader because colliders are added after them.
        public void Build(SceneContext context)
        {
            if (context.KeyLight == null || context.Navigation == null) return;
            context.KeyLight.intensity = .7f;
            RenderSettings.ambientLight = new Color(.45f, .48f, .52f);
            // The nursing room has a window: the sun shines in through it.
            context.Own(NursingDaylight.Apply(context.KeyLight, context.Navigation.View));
        }

        // The room's own task: its first training (the shipped room has the bed backrest, with an exam).
        public Training DefaultTraining(TrainingProject project) => project?.trainings?.FirstOrDefault(t => t?.steps?.Count > 0);

        public bool Recognizes(Transform node, out string equipmentKind)
        {
            var device = node == null ? null : DeviceLibrary.All.FirstOrDefault(d => d.SourceNode == node.name);
            equipmentKind = device?.Kind;
            return device != null;
        }

        // The device library reads its models from the shipped nursing room, whichever scene is open.
        public static void ConfigureLibrary(Catalogue catalogue, string streamingAssets)
        {
            var room = catalogue.environments.FirstOrDefault(e => e.environmentId == ShippedRoom);
            if (room != null) LibraryDevices.Configure(LocalPaths.Resolve(streamingAssets, "WorkplaceStudio/" + room.modelFile), room.modelSha256);
        }
    }
}
