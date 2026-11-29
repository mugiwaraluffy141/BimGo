using System;
using System.Linq;
using System.Numerics;
using BimGo.Format;
using BimGo.Scene;
using Microsoft.VisualStudio.TestTools.UnitTesting;

// The class belongs to the Tests namespace
namespace BimGo.Tests
{
    /// <summary>
    /// Round Z-A: room identity, level and area in a .bimgo (model.json), and older files without them.
    /// </summary>
    [TestClass]
    public sealed class RoomDataTests
    {
        private static RoomInfo Box(string number, string name, float x0, float y0, float x1, float y1) => new()
        {
            Number = number, Name = name, BottomZ = 0f, TopZ = 3f,
            Loops = new[] { new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) } },
            Min = new Vector2(x0, y0), Max = new Vector2(x1, y1)
        };

        private static RoomInfo[] SampleRooms()
        {
            RoomInfo a = Box("G01", "Lobby", 0, 0, 4, 3);
            RoomInfo identified = new()
            {
                Number = a.Number, Name = a.Name, BottomZ = a.BottomZ, TopZ = a.TopZ, Loops = a.Loops, Min = a.Min, Max = a.Max,
                UniqueId = "room-a", ElementId = 9001, LevelName = "Level 1", Area = 12f
            };
            return new[] { identified, Box("G02", "Office", 4, 0, 8, 3) };
        }

        [TestMethod]
        public void RoomData_RoundTripsThroughBimgo()
        {
            using var folder = new TempFolder();
            string path = folder.File("rooms.bimgo");
            Assert.IsTrue(BimGoWriter.Write(path, TestData.BuildDocument(rooms: SampleRooms()), TestData.Writer, FileKinds.SAVE, out string error), error);

            RoomInfo[] rooms = BimGoReader.Read(path, new LaunchSettings(), out error).Scene.Rooms;
            Assert.IsNotNull(rooms, error);
            Assert.AreEqual(2, rooms.Length);
            Assert.AreEqual("room-a", rooms[0].UniqueId);
            Assert.AreEqual(9001, rooms[0].ElementId);
            Assert.AreEqual("Level 1", rooms[0].LevelName);
            Assert.AreEqual(12f, rooms[0].Area, 1e-4f);

            Assert.IsNull(rooms[1].UniqueId);
            Assert.AreEqual(-1, rooms[1].ElementId);
            Assert.IsTrue(float.IsNaN(rooms[1].Area));
        }

        [TestMethod]
        public void RoomData_OlderFilesReadWithoutIdentity()
        {
            using var folder = new TempFolder();
            string path = folder.File("plain.bimgo");
            Assert.IsTrue(BimGoWriter.Write(path, TestData.BuildDocument(), TestData.Writer, FileKinds.SAVE, out string error), error);
            RoomInfo room = BimGoReader.Read(path, new LaunchSettings(), out error).Scene.Rooms.Single();
            Assert.IsTrue(float.IsNaN(room.Area));
            Assert.IsNull(room.LevelName);
        }
    }
}
