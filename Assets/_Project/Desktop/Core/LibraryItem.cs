using System;

namespace WorkplaceStudio.Core
{
    // One part in the shared library, as listed in its index. Content packs return these (Task 9 fills them).
    [Serializable] public sealed class LibraryItem
    {
        public string id, kind, equipmentKind, file, sha256, sourceScene;
        public LocalText title;
        public DeviceMount mount;
    }
}
