using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using BimGo.Format;
using BimGo.Scene;
using Microsoft.VisualStudio.TestTools.UnitTesting;

// The class belongs to the Tests namespace
namespace BimGo.Tests
{
    /// <summary>
    /// Comment issue fields (status, priority, assignee, replies, view, thumbnail) and room helpers.
    /// </summary>
    [TestClass]
    public sealed class CommentsAndRoomTests
    {
        [TestMethod]
        public void Comments_IssueFieldsRoundTripAndOlderFilesReadAsOpen()
        {
            using var folder = new TempFolder();
            string path = folder.File("Tower.bimgo-comments.json");
            var record = new CommentRecord
            {
                Text = "Door swing clashes with the bench", Status = CommentStatus.IN_PROGRESS, Priority = CommentPriority.HIGH,
                AssignedTo = " Sam ", Replies = new List<CommentReply> { new() { Text = "Checking", Author = "sam" }, new() { Text = "  " } },
                View = new CommentView { X = 10, Y = 20, Z = 30, Yaw = 1.5f, Pitch = -0.2f }, Thumbnail = "AAAA"
            };
            Assert.IsTrue(CommentFiles.Write(path, new CommentDocument { Comments = new List<CommentRecord> { record } }, out string error), error);

            CommentRecord read = CommentFiles.Read(path, out error).Comments.Single().Clean();
            Assert.AreEqual(CommentStatus.IN_PROGRESS, read.Status);
            Assert.AreEqual(CommentPriority.HIGH, read.Priority);
            Assert.AreEqual("Sam", read.AssignedTo);
            Assert.AreEqual(1, read.ReplyCount, "blank replies are dropped");
            Assert.AreEqual("Checking", read.Replies[0].Text);
            Assert.AreEqual(1.5f, read.View.Yaw);
            Assert.AreEqual("AAAA", read.Thumbnail);

            // A comment from before the upgrade
            File.WriteAllText(path, "{ \"comments\": [ { \"text\": \"Old one\", \"x\": 1, \"y\": 2, \"z\": 3 } ] }");
            CommentRecord old = CommentFiles.Read(path, out error).Comments.Single().Clean();
            Assert.AreEqual(CommentStatus.OPEN, old.Status);
            Assert.AreEqual(CommentPriority.NORMAL, old.Priority);
            Assert.IsNull(old.AssignedTo);
            Assert.AreEqual(0, old.ReplyCount);
            Assert.IsNull(old.View);
        }

        [TestMethod]
        public void Comments_CleanNormalisesUnknownValues()
        {
            CommentRecord record = new CommentRecord
            {
                Status = "CLOSED", Priority = "urgent", AssignedTo = "   ", Replies = new List<CommentReply>(),
                View = new CommentView { X = double.NaN }, Thumbnail = " "
            }.Clean();
            Assert.AreEqual(CommentStatus.CLOSED, record.Status);
            Assert.AreEqual(CommentPriority.NORMAL, record.Priority);
            Assert.IsNull(record.AssignedTo);
            Assert.IsNull(record.Replies);
            Assert.IsNull(record.View);
            Assert.IsNull(record.Thumbnail);
            Assert.AreEqual("In progress", CommentStatus.Label(CommentStatus.IN_PROGRESS));
            Assert.AreEqual("High", CommentPriority.Label("HIGH"));
        }

        [TestMethod]
        public void Room_ContainsAndDistanceToBoundary()
        {
            // A 4 × 3 room with a 1 × 1 hole (a shaft) in it
            var room = new RoomInfo
            {
                Loops = new[]
                {
                    new[] { new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 3), new Vector2(0, 3) },
                    new[] { new Vector2(1, 1), new Vector2(2, 1), new Vector2(2, 2), new Vector2(1, 2) }
                },
                Min = new Vector2(0, 0), Max = new Vector2(4, 3), BottomZ = 0, TopZ = 3
            };
            Assert.IsTrue(room.Contains(new Vector2(3, 2)));
            Assert.IsFalse(room.Contains(new Vector2(1.5f, 1.5f)), "the hole is outside");
            Assert.IsFalse(room.Contains(new Vector2(5, 1)));
            Assert.AreEqual(0.5f, room.DistanceToBoundary(new Vector2(3.5f, 2f)), 1e-5f);
            Assert.AreEqual(0.5f, room.DistanceToBoundary(new Vector2(1.5f, 2.5f)), 1e-5f, "the hole's edge counts");
        }
    }
}
