using System.Numerics;
using BimGo.Scene;

// The class belongs to the Game namespace
namespace BimGo.Game
{
    /// <summary>Stable element lookups, source housekeeping and the room readout.</summary>
    internal sealed partial class GameSession
    {
        private readonly Dictionary<long, int> _elementIndexById;
        private readonly Dictionary<string, int> _elementIndexByUniqueId = new(StringComparer.Ordinal);
        private int _roomIndex = -1;
        private Vector3 _roomCheckedAt = new(float.MaxValue);
        private float _roomBannerUntil;

        public bool IsTargetPresent(int element) => element >= 0 && element < Scene.Elements.Length && !_userHidden[element];

        public Vector3 ToRevit(Vector3 local) => local + Scene.OriginOffset;

        private void PumpSource(float dt) => Source.Pump(dt);

        public RoomInfo CurrentRoom => _roomIndex >= 0 ? Scene.Rooms[_roomIndex] : null;

        private void UpdateRoom()
        {
            if (Scene.Rooms.Length == 0) { return; }

            Vector3 feet = _player.Feet;
            if (Vector3.DistanceSquared(feet, _roomCheckedAt) < 0.05f * 0.05f) { return; }
            _roomCheckedAt = feet;

            int room = FindRoom(new Vector3(feet.X, feet.Y, feet.Z + 0.3f));
            if (room == _roomIndex) { return; }

            _roomIndex = room;
            if (room >= 0) { _roomBannerUntil = _clock + 2.4f; }
        }

        private int FindRoom(Vector3 point)
        {
            int best = -1;
            float bestHeight = float.MaxValue;
            bool bestIsHost = false;
            RoomInfo[] rooms = Scene.Rooms;

            for (int i = 0; i < rooms.Length; i++)
            {
                RoomInfo room = rooms[i];
                bool isHost = room.Link == 0;
                if (bestIsHost && !isHost) { continue; }
                if (point.Z < room.BottomZ || point.Z > room.TopZ) { continue; }
                if (point.X < room.Min.X || point.X > room.Max.X || point.Y < room.Min.Y || point.Y > room.Max.Y) { continue; }

                bool inside = false;
                foreach (Vector2[] loop in room.Loops)
                {
                    if (InsidePolygon(loop, point.X, point.Y)) { inside = !inside; }
                }
                if (!inside) { continue; }

                float height = room.TopZ - room.BottomZ;
                if (height < bestHeight || (isHost && !bestIsHost))
                {
                    best = i;
                    bestHeight = height;
                    bestIsHost = isHost;
                }
            }
            return best;
        }

        private static bool InsidePolygon(Vector2[] polygon, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                Vector2 a = polygon[i], b = polygon[j];
                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                {
                    inside = !inside;
                }
            }
            return inside;
        }
    }
}
