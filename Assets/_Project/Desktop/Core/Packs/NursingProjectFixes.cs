using System.Linq;

namespace WorkplaceStudio.Core
{
    // Fix-ups for formatVersion 1 projects of the shipped nursing skills room. They run while the project is read,
    // which happens before any Unity pack exists, so they live here beside the pack's other engine-free code.
    static class NursingProjectFixes
    {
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
