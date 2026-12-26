using System.Linq;

namespace WorkplaceStudio.Core
{
    // Fix-ups for formatVersion 1 projects of the shipped nursing skills room. They run while the project is read,
    // which happens before any Unity pack exists, so they live here beside the pack's other engine-free code.
    public static class NursingProjectFixes
    {
        // Only replace the old stock text. Keep descriptions edited by an instructor.
        public static void RefreshDescriptions(TrainingProject project, Catalogue catalogue)
        {
            if (project.environmentId != "nursing-skills-room") return;
            var room = catalogue?.environments.Find(item => item.environmentId == project.environmentId);
            if (room == null) return;
            const string oldText = "Explore the equipment, then use the practice controls. This room uses generic equipment for introductory skills practice.";
            foreach (var spot in project.editor.hotspots)
            {
                if (spot.description != oldText) continue;
                var original = room.editor.hotspots.Find(item => item.id == spot.id && item.targetNode == spot.targetNode);
                if (original == null) continue;
                spot.description = original.description;
                spot.descriptionTr = original.descriptionTr;
            }
        }

        public static void Apply(TrainingProject project)
        {
            var editor = project.editor;
            if (project.environmentId != "nursing-skills-room" || editor?.environmentId != project.environmentId) return;
            // Remove the original dispenser and viewpoint. The device library can still place its own.
            project.equipment.RemoveAll(device => device?.id == "hygiene-01" && device.kind == "hygiene" &&
                device.nodeName == "NR_HandRub" && device.library == null);
            editor.hotspots?.RemoveAll(spot => spot?.id == "nursing-hygiene-point");
            if (editor.hotspots != null && editor.hotspots.All(spot => spot != null) &&
                editor.zones != null && editor.zones.All(area => area != null) &&
                editor.zones.Any(area => area.id == "nursing-hygiene"))
                AreaHierarchy.Remove(editor, "nursing-hygiene");

            // Refresh the old stock waste view while keeping viewpoints an instructor has edited.
            var wasteView = editor.zones?.Find(area => area?.id == "nursing-waste")?.camera;
            if (wasteView?.position?.SequenceEqual(new[] { 1.55f, 1.55f, 2.6f }) == true &&
                wasteView.target?.SequenceEqual(new[] { 3.05f, .45f, 2.75f }) == true && wasteView.fovDegrees == 50f)
            {
                wasteView.position = new[] { 1.55f, 1.44f, .58f };
                wasteView.target = new[] { 3.19f, .44f, .27f };
                wasteView.fovDegrees = 57f;
            }
            var wastePoint = editor.hotspots?.Find(spot => spot?.id == "nursing-waste-point" && spot.targetNode == "NR_Waste_Medical");
            if (wastePoint?.position?.SequenceEqual(new[] { 3.05f, .56f, 2.75f }) == true)
                wastePoint.position = new[] { 3.19f, .56f, .27f };
        }
    }
}
