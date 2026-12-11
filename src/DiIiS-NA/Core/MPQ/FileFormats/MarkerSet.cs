using CrystalMpq;
using System.IO;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Collision;
using DiIiS_NA.GameServer.Core.Types.Math;
using Gibbed.IO;
using System.Collections.Generic;
using DiIiS_NA.GameServer.Core.Types.TagMap;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.MarkerSet)]
    public class MarkerSet : FileFormat
    {
        public Header Header { get; private set; }
        public List<Marker> Markers;
        public List<Circle> NoSpawns { get; private set; }
        public AABB AABB { get; private set; }
        public bool ContainsActorLocations { get; private set; }
        public int NLabel { get; private set; }
        public int SpecialIndexCount { get; private set; }
        public List<short> SpecialIndexList { get; private set; }

        private static readonly List<Circle> EmptyCircles = new();
        private static readonly List<short> EmptyShorts = new();
        private const int MarkerRecordSize = 208;

        public MarkerSet(IAssetFile file)
        {
            using var stream = file.Open();
            Header = new Header(stream);//0
            Markers = stream.ReadSerializedData<Marker>(MarkerRecordSize); //28
            stream.Position += 4;
            stream.Position += 8; // NoSpawns (unread)
            NoSpawns = EmptyCircles;
            stream.Position += (15 * 4);
            AABB = new AABB(stream); //160
            //stream.Position += (14 * 4);
            int i0 = stream.ReadValueS32(); //184

            if (i0 != 0 && i0 != 1)
                //this.ContainsActorLocations = false;
                throw new System.Exception("Farmy thought this field is a bool, but apparently its not");
            else
                ContainsActorLocations = i0 == 1;

            NLabel = stream.ReadValueS32(); //200
            SpecialIndexCount = stream.ReadValueS32(); //204
            stream.Position += 8; // SpecialIndexList (unread)
            SpecialIndexList = EmptyShorts;
        }

        /// <summary>
        /// Reads only the markers Scene.PreCacheMarkers() keeps (skipping lights, particles, sounds, etc.
        /// before allocating Marker/PRTransform/TagMap/strings).
        /// </summary>
        public static List<Marker> ReadPreCacheMarkers(IAssetFile file)
        {
            using var stream = file.Open();
            stream.Position = 28; // past Header (28 bytes) to Markers offset/size
            int offset = stream.ReadValueS32();
            int size = stream.ReadValueS32();
            if (size <= 0 || offset <= 0 || offset + 16L + size > stream.Length)
                return null;

            long pos = offset + 16L;
            long end = pos + size;
            List<Marker> markers = null;

            while (pos + MarkerRecordSize <= end)
            {
                stream.Position = pos + 128; // Marker.Type
                var type = (MarkerType)stream.ReadValueS32();
                switch (type)
                {
                    case MarkerType.AmbientSound:
                    case MarkerType.Light:
                    case MarkerType.Particle:
                    case MarkerType.SubScenePosition:
                    case MarkerType.AudioVolume:
                    case MarkerType.MinimapMarker:
                    case MarkerType.Script:
                    case MarkerType.Event:
                        pos += MarkerRecordSize;
                        continue;
                }

                stream.Position = pos;
                var marker = new Marker();
                marker.Read(stream);
                markers ??= new List<Marker>();
                markers.Add(marker);
                pos += MarkerRecordSize;
            }

            markers?.TrimExcess();
            return markers;
        }
    }

    public class Marker : ISerializableData
    {
        private static readonly List<MarkerLink> EmptyMarkerLinks = new();

        public string Name { get; private set; }
        public MarkerType Type { get; private set; }
        public PRTransform PRTransform { get; private set; }
        public SNOHandle SNOHandle { get; private set; }
        public TagMap TagMap { get; private set; }
        public int MarkerLinksCount { get; private set; }
        public List<MarkerLink> MarkerLinks = EmptyMarkerLinks;

        public void Read(Stream stream)
        {
            Name = stream.ReadFixedAsciiString(128);
            Type = (MarkerType)stream.ReadValueS32();
            PRTransform = new PRTransform(stream);
            SNOHandle = new SNOHandle(stream);
            TagMap = stream.ReadSerializedItem<TagMap>();
            stream.Position += 8;
            MarkerLinksCount = stream.ReadValueS32();
            stream.Position += 8; // MarkerLinks (unread)
            stream.Position += (3 * 4);
        }

        public override string ToString()
        {
            return string.Format("{0}, {1}", Name, SNOHandle.Name);
        }
    }

    public class Circle : ISerializableData
    {
        public Vector2F Center { get; private set; }
        public float Radius { get; private set; }

        public void Read(Stream stream)
        {
            Center = new Vector2F(stream.ReadValueF32(), stream.ReadValueF32());
            Radius = stream.ReadValueF32();
        }
    }

    public class MarkerLink : ISerializableData
    {
        public string String1 { get; private set; }
        public string String2 { get; private set; }

        public void Read(Stream stream)
        {
            String1 = stream.ReadString(128, true);
            String2 = stream.ReadString(128, true);
        }
    }

    public enum MarkerType
    {
        Actor = 0,
        Light = 1,
        Camera = 3,
        AudioVolume = 4,
        WeatherVolume = 5,
        AmbientSound = 6,
        Particle = 7,

        Scene = 9,
        Encounter = 10,

        SceneGroup = 12,
        Script = 13,
        Adventure = 14,


        SubScenePosition = 16,

        MinimapMarker = 28,
        Event = 29,
        Conductror = 30,
        EffectGroup = 31,

        GizmoLocationA = 50,
        GizmoLocationB = 51,
        GizmoLocationC = 52,
        GizmoLocationD = 53,
        GizmoLocationE = 54,
        GizmoLocationF = 55,
        GizmoLocationG = 56,
        GizmoLocationH = 57,
        GizmoLocationI = 58,
        GizmoLocationJ = 59,
        GizmoLocationK = 60,
        GizmoLocationL = 61,
        GizmoLocationM = 62,
        GizmoLocationN = 63,
        GizmoLocationO = 64,
        GizmoLocationP = 65,
        GizmoLocationQ = 66,
        GizmoLocationR = 67,
        GizmoLocationS = 68,
        GizmoLocationT = 69,
        GizmoLocationU = 70,
        GizmoLocationV = 71,
        GizmoLocationW = 72,
        GizmoLocationX = 73,
        GizmoLocationY = 74,
        GizmoLocationZ = 75,
    }
}
