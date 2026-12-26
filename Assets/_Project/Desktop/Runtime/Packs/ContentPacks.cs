using System.Collections.Generic;

namespace WorkplaceStudio.Desktop
{
    public static class ContentPacks
    {
        public static IReadOnlyList<IContentPack> All { get; } = new IContentPack[] { new NursingPack(), new CockpitPack(), new BenchPack() };

        // The walking speed a pack wants in the scene, or null for the default.
        public static float? WalkSpeed(LoadedScene scene) => scene != null && NursingPack.IsRoom(scene.Root.transform) ? NursingPack.WalkSpeed : (float?)null;
    }
}
