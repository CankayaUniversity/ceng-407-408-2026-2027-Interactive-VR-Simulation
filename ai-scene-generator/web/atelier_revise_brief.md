## This is a revision of an existing scene
This is a revision of an existing scene. The trainer wants to change a scene that was already built from these
photos; `request.txt` says what should change.

- {scene}
- Run all seven layers again, in order, with `python atelier.py stage <n> --voice "..."`. A layer that does not
  change needs no edits, but run it again so every stage picture shows the revised scene.
- `current_points.json` holds the scene's current training points (Blender coordinates, the same format as
  `hotspots.json`). Copy them into `hotspots.json` as they are, `"id"` values included:
  - change a point only when the request asks for it;
  - when the object of a point is removed, leave the point out and add its id to a `"removed": ["<id>", ...]`
    list in `hotspots.json`;
  - new points get no `"id"`.
- `photo-2.jpg`, `photo-3.jpg` ... (when present) show the same place from another angle or close up. Use them
  together with `photo.jpg`. If the request is empty, use them to correct and complete what `photo.jpg` could not
  show.
