using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // Where a library device was put in the room: a point in the model's coordinates (like hotspot
    // positions), a turn about the vertical axis, and whether it stands on a surface or hangs on a wall.
    [Serializable] public sealed class DevicePlacement
    {
        public const string Floor = "floor", Wall = "wall";
        public float[] position;
        public float yawDegrees;
        public string mount = Floor;
        public DevicePlacement Copy() => new DevicePlacement { position = (float[])position?.Clone(), yawDegrees = yawDegrees, mount = mount };
    }

    public enum DeviceMount { Floor, Wall, FloorOrWall }

    // One interactive device an instructor can add to any room. Its look comes from the nursing
    // skills room model or is built in code; its behaviour, training, task editor and exam are the
    // same as the room's own device of that kind.
    public sealed class LibraryDevice
    {
        public string Kind { get; }
        public string Title { get; }
        public string Description { get; }
        public string Badge { get; }
        public DeviceMount Mount { get; }
        // The node of the device in its source; parts are found below it.
        public string SourceNode { get; }
        public string ScreenNode { get; }
        public string MotionNode { get; }
        public string AuxiliaryNode { get; }
        // True: taken from the nursing skills room model. False: built in code.
        public bool FromModel { get; }
        internal LibraryDevice(string kind, string title, string badge, DeviceMount mount, bool fromModel, string sourceNode, string description,
            string screen = null, string motion = null, string auxiliary = null)
        {
            Kind = kind; Title = title; Badge = badge; Mount = mount; FromModel = fromModel; SourceNode = sourceNode; Description = description;
            ScreenNode = screen; MotionNode = motion; AuxiliaryNode = auxiliary;
        }
        public bool Allows(string mount) => mount == DevicePlacement.Floor ? Mount != DeviceMount.Wall
            : mount == DevicePlacement.Wall && Mount != DeviceMount.Floor;
        public string MountText => Mount == DeviceMount.Floor ? "Stands on the floor" : Mount == DeviceMount.Wall ? "Mounts on a wall" : "On a table, trolley or wall";
    }

    public static class DeviceLibrary
    {
        // Library devices are named after their equipment ID, so two of a kind never share a node name.
        public const string NodePrefix = "LIB_";
        public static readonly IReadOnlyList<LibraryDevice> All = new[]
        {
            new LibraryDevice("bed", "Adjustable patient bed", "BED", DeviceMount.Floor, true, "NR_Bed",
                "Brake, height, backrest, side rail and a privacy curtain.", motion: "NR_Bed_Backrest", auxiliary: "NR_Bed_Rail"),
            new LibraryDevice("monitor", "Patient monitor", "MON", DeviceMount.FloorOrWall, true, "NR_Monitor",
                "Vital signs with an alarm demo to identify and silence.", screen: "NR_Monitor_Display"),
            new LibraryDevice("pump", "Infusion pump", "IV", DeviceMount.FloorOrWall, true, "NR_Pump",
                "Door, infusion set, rate keys, start and pause.", screen: "NR_Pump_Display", motion: "NR_Pump_Door"),
            new LibraryDevice("call", "Nurse call", "CALL", DeviceMount.Wall, true, "NR_NurseCall",
                "A patient call to answer within a time limit.", auxiliary: "NR_Call_Light"),
            new LibraryDevice("oxygen", "Oxygen flowmeter", "O2", DeviceMount.Wall, false, "NR_Oxygen",
                "Outlet, flowmeter, nasal cannula and a flow to set and read."),
            new LibraryDevice("hygiene", "Hand-rub dispenser", "RUB", DeviceMount.Wall, false, "NR_HandRub",
                "A dose of hand rub and questions on the moments for hand hygiene."),
            new LibraryDevice("waste", "Waste containers", "BIN", DeviceMount.Floor, false, "NR_Waste",
                "General, medical and sharps containers with items to sort."),
            new LibraryDevice("bp", "Blood pressure monitor", "BP", DeviceMount.Wall, false, "NR_BloodPressure",
                "Cuff, measurement and the range of the reading.", screen: "NR_BloodPressure_Display"),
        };

        public static LibraryDevice Find(string kind) => All.FirstOrDefault(item => item.Kind == kind);
        public static string NodeName(string id) => NodePrefix + id;

        // A new device of this kind, with an ID and title not yet used in the project.
        public static EquipmentDefinition Create(LibraryDevice item, IEnumerable<EquipmentDefinition> existing, DevicePlacement placement)
        {
            var list = existing.ToList();
            int sameKind = list.Count(d => d.kind == item.Kind);
            int number = sameKind + 1;
            string id;
            while (true)
            {
                id = item.Kind + "-" + number.ToString("00");
                if (!list.Any(d => d.id == id || d.nodeName == NodeName(id))) break;
                number++;
            }
            string title = sameKind == 0 ? item.Title : item.Title + " " + (sameKind + 1);
            while (list.Any(d => d.title == title)) title = item.Title + " " + ++sameKind;
            return new EquipmentDefinition
            {
                id = id, title = title, kind = item.Kind, library = item.Kind, nodeName = NodeName(id),
                screenNode = item.ScreenNode, motionNode = item.MotionNode, auxiliaryNode = item.AuxiliaryNode, placement = placement.Copy()
            };
        }

        public static void Validate(EquipmentDefinition device)
        {
            var item = Find(device.library) ?? throw new InvalidDataException("The device library has no \"" + device.library + "\".");
            if (device.kind != item.Kind || device.nodeName != NodeName(device.id) || device.screenNode != item.ScreenNode ||
                device.motionNode != item.MotionNode || device.auxiliaryNode != item.AuxiliaryNode)
                throw new InvalidDataException("A library device does not match its library entry.");
            var placement = device.placement ?? throw new InvalidDataException("A library device needs a place in the room.");
            TrainingValidation.Vector(placement.position, "Device position");
            if (float.IsNaN(placement.yawDegrees) || float.IsInfinity(placement.yawDegrees) || Math.Abs(placement.yawDegrees) > 3600)
                throw new InvalidDataException("Device rotation is invalid.");
            if (!item.Allows(placement.mount)) throw new InvalidDataException(item.Title + ": " + item.MountText.ToLowerInvariant() + ".");
        }
    }
}
