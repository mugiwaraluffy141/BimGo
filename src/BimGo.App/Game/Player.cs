using System.Numerics;

// The class belongs to the Game namespace
namespace BimGo.Game
{
    /// <summary>
    /// The viewer's camera pose: a free-fly position and look angles, plus home. The position is held as "feet"
    /// (camera minus <see cref="EYE_HEIGHT"/>) so saved bookmarks, comment views, BCF viewpoints and spawn keep the
    /// camera they were stored with.
    /// </summary>
    internal sealed class Player
    {
        #region Constants

        /// <summary>The fixed distance (m) between a stored "feet" position and the camera, and the default for records saved without one.</summary>
        public const float EYE_HEIGHT = Format.BookmarkRecord.EYE_HEIGHT;

        private const float LOOK_SCALE = 0.0022f;

        /// <summary>
        /// The feet that put the camera where a saved view had it: stored feet plus the eye height it was saved with
        /// (null: <see cref="EYE_HEIGHT"/>), less <see cref="EYE_HEIGHT"/>.
        /// </summary>
        public static Vector3 FeetFor(Vector3 savedFeet, float? savedEyeHeight)
            => savedFeet + new Vector3(0f, 0f, (savedEyeHeight ?? EYE_HEIGHT) - EYE_HEIGHT);

        #endregion

        #region State

        /// <summary>Yaw (radians).</summary>
        public float Yaw;

        /// <summary>Pitch (radians).</summary>
        public float Pitch;

        /// <summary>Feet position: the camera minus <see cref="EYE_HEIGHT"/>.</summary>
        public Vector3 Feet { get; private set; }

        /// <summary>Home feet position.</summary>
        public Vector3 HomeFeet { get; private set; }

        /// <summary>Home yaw (radians).</summary>
        public float HomeYaw { get; private set; }

        /// <summary>Home pitch (radians).</summary>
        public float HomePitch { get; private set; }

        #endregion

        #region Look

        /// <summary>
        /// Turns by angles (radians): positive yaw turns left, positive pitch looks up.
        /// </summary>
        public void Turn(float yaw, float pitch)
        {
            Yaw += yaw;
            Pitch = Math.Clamp(Pitch + pitch, -1.55f, 1.55f);
            if (Yaw > MathF.PI) { Yaw -= MathF.Tau; }
            if (Yaw < -MathF.PI) { Yaw += MathF.Tau; }
        }

        /// <summary>
        /// Applies mouse look.
        /// </summary>
        public void Look(float dx, float dy, float sensitivity, bool invertY)
        {
            Yaw -= dx * LOOK_SCALE * sensitivity;
            Pitch += (invertY ? dy : -dy) * LOOK_SCALE * sensitivity;
            Pitch = Math.Clamp(Pitch, -1.55f, 1.55f);
            if (Yaw > MathF.PI) { Yaw -= MathF.Tau; }
            if (Yaw < -MathF.PI) { Yaw += MathF.Tau; }
        }

        #endregion

        #region Teleport and home

        /// <summary>
        /// Moves the camera to a feet position, optionally turning it.
        /// </summary>
        public void TeleportTo(Vector3 feet, float? yaw = null, float? pitch = null)
        {
            Feet = feet;
            if (yaw.HasValue) { Yaw = yaw.Value; }
            if (pitch.HasValue) { Pitch = pitch.Value; }
        }

        /// <summary>
        /// Sets home to the current position and view.
        /// </summary>
        public void SetHome()
        {
            HomeFeet = Feet;
            HomeYaw = Yaw;
            HomePitch = Pitch;
        }

        /// <summary>
        /// Sets home explicitly.
        /// </summary>
        public void SetHome(Vector3 feet, float yaw, float pitch)
        {
            HomeFeet = feet;
            HomeYaw = yaw;
            HomePitch = pitch;
        }

        /// <summary>
        /// Returns to home.
        /// </summary>
        public void GoHome() => TeleportTo(HomeFeet, HomeYaw, HomePitch);

        #endregion
    }
}
