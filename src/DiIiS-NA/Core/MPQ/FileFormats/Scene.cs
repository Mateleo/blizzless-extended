using System.Collections.Generic;
using System.IO;
using CrystalMpq;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.Collision;
using Gibbed.IO;
using System.Drawing;
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Scene)]
    public class Scene : FileFormat
    {
        public Header Header { get; private set; }
        public int Int0 { get; private set; }
        public bool NoSpawn { get; private set; }
        public AABB AABBBounds { get; private set; }
        public AABB AABBMarketSetBounds { get; private set; }
        public NavMeshDef NavMesh { get; private set; }
        public List<int> MarkerSets { get; private set; }
        public List<int> Exclusions { get; private set; }
        public List<int> Inclusions { get; private set; }
        public string LookLink { get; private set; }
        public int Int1 { get; private set; }
        public List<MsgTriggeredEvent> MsgTriggeredEvent { get; private set; }
        public NavZoneDef NavZone { get; private set; }
        public int F0 { get; private set; }
        public int SNOAppearance { get; private set; }
        public int SNOPhysMesh { get; private set; }

        private static readonly List<int> EmptyIntList = new();
        private static readonly List<MsgTriggeredEvent> EmptyMsgTriggeredEventList = new();
        private static readonly List<NavCell> EmptyNavCellList = new();
        private static readonly List<NavCellLookup> EmptyNavCellLookupList = new();
        private static readonly List<NavGridSquare> EmptyNavGridSquareList = new();
        private static readonly List<NavCellBorderData> EmptyNavCellBorderDataList = new();

        /// <summary>
        /// Reads only Header.SNOId and MarkerSets from a scene file without deserializing its NavMesh or NavZone.
        /// Used by Scene.PreCacheMarkers() so unvisited scenes stay lazy-loaded.
        /// </summary>
        public static List<int> ReadMarkerSets(IAssetFile file, out int snoId)
        {
            using var stream = file.Open();
            stream.Position = 16; // Header.SNOId
            snoId = stream.ReadValueS32();
            stream.Position = 248; // MarkerSets offset/size (232 + 16 file header)
            return stream.ReadSerializedInts();
        }

        public Scene(IAssetFile file)
        {
            using var stream = file.Open();
            Header = new Header(stream);
            ///+16
            Int0 = stream.ReadValueS32(); //12 - 28
            AABBBounds = new AABB(stream); //16 - 32
            AABBMarketSetBounds = new AABB(stream); //40 - 56
            NavMesh = new NavMeshDef(stream); //64 - 80
            stream.Position += 8; // Exclusions (unread)
            Exclusions = EmptyIntList;
            stream.Position += (14 * 4);
            stream.Position += 8; // Inclusions (unread)
            Inclusions = EmptyIntList;
            stream.Position += (14 * 4);
            MarkerSets = stream.ReadSerializedInts(); //232 - 248
            stream.Position += (14 * 4);
            LookLink = stream.ReadFixedAsciiString(64); //296 - 312
            //stream.Position += (14 * 4;
            stream.Position += 8; // MsgTriggeredEvent (unread)
            MsgTriggeredEvent = EmptyMsgTriggeredEventList;
            Int1 = stream.ReadValueS32(); //368 - 384
            stream.Position += (3 * 4);
            NavZone = new NavZoneDef(stream); //384 - 400
            SNOAppearance = stream.ReadValueS32(); //520 - 536
            stream.Position += 4;
            SNOPhysMesh = stream.ReadValueS32(); //528 - 544

            NoSpawn = false;
            int NoSpawnSquares = 0;

            var squares = CollectionsMarshal.AsSpan(NavMesh.Squares);
            for (int i = 0; i < squares.Length; i++)
            {
                if ((squares[i].Flags & NavCellFlags.NoSpawn) != 0)
                {
                    NoSpawnSquares++;
                }
            }

            if ((squares.Length - NoSpawnSquares) < (squares.Length / 10)) NoSpawn = true;
        }

        public class NavMeshDef
        {
            public int SquaresCountX { get; private set; }
            public int SquaresCountY { get; private set; }
            public int Int0 { get; private set; }
            public int NavMeshSquareCount { get; private set; }
            public float Float0 { get; private set; }
            public List<NavMeshSquare> Squares = new List<NavMeshSquare>();

            //public string Filename { get; private set; }

            public NavMeshDef(Stream stream)
            {
                SquaresCountX = stream.ReadValueS32();
                SquaresCountY = stream.ReadValueS32();
                Int0 = stream.ReadValueS32();
                NavMeshSquareCount = stream.ReadValueS32();
                Float0 = stream.ReadValueF32();
                Squares = ReadNavMeshSquares(stream);
                stream.Position += (3 * 4);
                //this.Filename = stream.ReadString(256, true);
            }

            private static List<NavMeshSquare> ReadNavMeshSquares(Stream stream)
            {
                int offset = stream.ReadValueS32();
                int size = stream.ReadValueS32();
                if (size <= 0 || offset <= 0 || offset + 16L + size > stream.Length)
                    return new List<NavMeshSquare>();

                int count = size / 8;
                var items = new List<NavMeshSquare>(count);
                if (BitConverter.IsLittleEndian && Unsafe.SizeOf<NavMeshSquare>() == 8 && (size & 7) == 0 &&
                    stream is MemoryStream ms && ms.TryGetBuffer(out var seg))
                {
                    CollectionsMarshal.SetCount(items, count);
                    seg.AsSpan(offset + 16, size).CopyTo(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(items)));
                    return items;
                }

                var oldPos = stream.Position;
                stream.Position = offset + 16;
                for (int i = 0; i < count; i++)
                {
                    var sq = new NavMeshSquare();
                    sq.Read(stream);
                    items.Add(sq);
                }
                stream.Position = oldPos;
                return items;
            }
        }

        public class NavZoneDef
        {
            public int NavCellCount { get; private set; }
            public List<NavCell> NavCells = EmptyNavCellList;
            public int NeighbourCount { get; private set; }
            public List<NavCellLookup> NavCellNeighbours = EmptyNavCellLookupList;
            public float Float0 { get; private set; }
            public float Float1 { get; private set; }
            public int Int2 { get; private set; }
            public Vector2D V0 { get; private set; }
            public List<NavGridSquare> GridSquares = EmptyNavGridSquareList;
            public int Int3 { get; private set; }
            public List<NavCellLookup> CellLookups = EmptyNavCellLookupList;
            public int BorderDataCount { get; private set; }
            public List<NavCellBorderData> BorderData = EmptyNavCellBorderDataList;

            public NavZoneDef(Stream stream)
            {
                NavCellCount = stream.ReadValueS32();
                stream.Position += (3 * 4);
                stream.Position += 8; // NavCells (unread; ~82 MB of NavCell + Vector3D across scenes)

                NeighbourCount = stream.ReadValueS32();
                stream.Position += (3 * 4);
                stream.Position += 8; // NavCellNeighbours (unread)

                Float0 = stream.ReadValueF32();
                Float1 = stream.ReadValueF32();
                Int2 = stream.ReadValueS32();
                V0 = new Vector2D(stream);

                stream.Position += (3 * 4);
                stream.Position += 8; // GridSquares (unread)

                Int3 = stream.ReadValueS32();
                stream.Position += (3 * 4);
                stream.Position += 8; // CellLookups (unread)

                BorderDataCount = stream.ReadValueS32();
                stream.Position += (3 * 4);
                stream.Position += 8; // BorderData (unread)
            }
        }

        // Structs, not classes: the game's scenes hold about 30 million navmesh squares, 6 million cell lookups and
        // 1.6 million grid squares. As objects each carried a 16-byte header and an 8-byte reference for 4 to 8 bytes
        // of data, over 1 GB of the server's heap.
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct NavMeshSquare : ISerializableData
        {
            public float Z { get; private set; }
            public NavCellFlags Flags { get; private set; }

            public void Read(Stream stream)
            {
                Z = stream.ReadValueF32();
                Flags = (NavCellFlags)stream.ReadValueS32();
            }
        }

        public class NavCell : ISerializableData
        {
            public Vector3D Min { get; private set; }
            public Vector3D Max { get; private set; }
            public NavCellFlags Flags { get; private set; }
            public short NeighbourCount { get; private set; }
            public int NeighborsIndex { get; private set; }
            public RectangleF Bounds { get { return new RectangleF(Min.X, Min.Y, Max.X - Min.X, Max.Y - Min.Y); } }
            public void Read(Stream stream)
            {
                Min = new Vector3D(stream.ReadValueF32(), stream.ReadValueF32(), stream.ReadValueF32());
                Max = new Vector3D(stream.ReadValueF32(), stream.ReadValueF32(), stream.ReadValueF32());
                Flags = (NavCellFlags)stream.ReadValueS16();
                NeighbourCount = stream.ReadValueS16();
                NeighborsIndex = stream.ReadValueS32();
            }
        }

        /// <summary>
        /// Flags for NavCell.
        /// </summary>
        [Flags]
        public enum NavCellFlags : int
        {
            AllowWalk = 0x1,
            AllowFlier = 0x2,
            AllowSpider = 0x4,
            LevelAreaBit0 = 0x8,
            LevelAreaBit1 = 0x10,
            NoNavMeshIntersected = 0x20,
            NoSpawn = 0x40,
            Special0 = 0x80,
            Special1 = 0x100,
            SymbolNotFound = 0x200,
            AllowProjectile = 0x400,
            AllowGhost = 0x800,
            RoundedCorner0 = 0x1000,
            RoundedCorner1 = 0x2000,
            RoundedCorner2 = 0x4000,
            RoundedCorner3 = 0x8000
        }

        public struct NavCellLookup : ISerializableData
        {
            public short Flags { get; private set; }
            public short WCell { get; private set; }

            public void Read(Stream stream)
            {
                Flags = stream.ReadValueS16();
                WCell = stream.ReadValueS16();
            }
        }

        public struct NavGridSquare : ISerializableData
        {
            public short Flags { get; private set; }
            public short W1 { get; private set; }
            public short W2 { get; private set; }

            public void Read(Stream stream)
            {
                Flags = stream.ReadValueS16();
                W1 = stream.ReadValueS16();
                W2 = stream.ReadValueS16();
            }
        }

        public class NavCellBorderData : ISerializableData
        {
            public short W0 { get; private set; }
            public short W1 { get; private set; }

            public void Read(Stream stream)
            {
                W0 = stream.ReadValueS16();
                W1 = stream.ReadValueS16();
            }
        }
    }
}
