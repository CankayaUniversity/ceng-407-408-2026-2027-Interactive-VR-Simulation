using System;

namespace WorkplaceStudio.Core
{
    // One part in the shared library, as listed in its index. Content packs return these (Task 9 fills them).
    [Serializable] public sealed class LibraryItem
    {
        public string id, kind, equipmentKind, file, sha256, sourceScene;
        public LocalText title, description;
        // The node it was cut from: the panel shows which models of a scene are in the library already.
        public string sourceNode;
        public DeviceMount mount;
    }
}
