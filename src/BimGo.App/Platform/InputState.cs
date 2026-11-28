using System.Numerics;
using BimGo.Scene;

// The class belongs to the Platform namespace
namespace BimGo.Platform
{
    /// <summary>
    /// Keyboard / mouse state gathered from window messages for one frame.
    /// "Pressed" flags are edges (first press only, auto-repeat ignored) and are cleared by <see cref="EndFrame"/>.
    /// <para>
    /// Input round B2: game code asks for <b>actions</b> (<see cref="Pressed(InputAction)"/>, <see cref="Down(InputAction)"/>),
    /// which the key map (<see cref="Hotkeys.Map"/>) resolves to keys; raw keys (<see cref="IsPressed(int)"/>) are left
    /// for text boxes. Mouse buttons live in the key arrays under their virtual-key codes (LMB 1, RMB 2, MMB 4,
    /// Mouse 4 / 5 = 5 / 6), so they bind like keys; the wheel reads as two codes of its own.
    /// </para>
    /// </summary>
    internal sealed class InputState : IKeyState
    {
        private readonly bool[] _down = new bool[256];
        private readonly bool[] _pressed = new bool[256];
        private readonly bool[] _repeated = new bool[256];
        private readonly char[] _chars = new char[64];
        private bool _leftReleased;
        private readonly List<PointerEvent> _pointerEvents = new();
        public IReadOnlyList<PointerEvent> PointerEvents => _pointerEvents;
        public int ClickRevision { get; private set; }
        private Vector2? _pointerPositionAfterFrame;

        /// <summary>
        /// Capture the current stream into a reusable PointerEventBatch; apply it with Handled set only for
        /// messages the caller routed. Only indices below Count are read (arrays may have spare capacity).
        /// Unhandled messages (including movement and the other button) remain in order. Legacy left/right press
        /// flags reflect each button's last native press; a handled press is never replayed. Remaining legacy
        /// mouse hit-tests use the latest pending native press position, restored to the actual cursor at EndFrame.
        /// Own consumption advances ClickRevision; gesture owners must acknowledge that revision after applying.
        /// </summary>
        public void ConsumePointerEvents(PointerEventBatch batch)
        {
            _pointerEvents.Clear();
            bool anyHandled = false, hasPress = false, hasRightPress = false;
            for (int i = 0; i < batch.Count; i++)
            {
                hasPress |= batch.Events[i].Kind == PointerEventKind.Down;
                hasRightPress |= batch.Events[i].Kind == PointerEventKind.RightDown;
                if (!batch.Handled[i]) { _pointerEvents.Add(batch.Events[i]); }
                else { anyHandled = true; }
            }
            for (int i = batch.Count - 1; i >= 0; i--)
            {
                if (batch.Events[i].Kind != PointerEventKind.Up) { continue; }
                if (batch.Handled[i]) { _leftReleased = false; }
                break;
            }
            if (hasPress)
            {
                _pressed[KeyCodes.LEFT_MOUSE] = batch.PendingPress.HasValue;
            }
            if (hasRightPress) { _pressed[KeyCodes.RIGHT_MOUSE] = batch.PendingRightPress.HasValue; }
            PointerEvent? pending = batch.PendingMousePress;
            if (pending.HasValue)
            {
                _pointerPositionAfterFrame ??= MousePosition;
                MousePosition = new Vector2(pending.Value.X, pending.Value.Y);
            }
            if (anyHandled) { ClickRevision++; }
        }

        public void OnPointer(PointerEventKind kind, uint time, int x, int y, bool control, bool shift, bool alt)
        {
            MousePosition = new Vector2(x, y);
            _pointerEvents.Add(new PointerEvent(kind, time, x, y, control, shift, alt));
        }

        private void CancelPointerClicks()
        {
            _pointerEvents.Clear();
            ClickRevision++;
        }

        /// <summary>Raw mouse delta X (counts) this frame.</summary>
        public float MouseDeltaX { get; private set; }

        /// <summary>Raw mouse delta Y (counts) this frame.</summary>
        public float MouseDeltaY { get; private set; }

        /// <summary>Wheel notches this frame (positive = away from user).</summary>
        public int Wheel { get; private set; }

        /// <summary>Cursor position in client pixels.</summary>
        public Vector2 MousePosition { get; private set; }

        /// <summary>Left button held.</summary>
        public bool LeftDown => _down[KeyCodes.LEFT_MOUSE];

        /// <summary>Right button held.</summary>
        public bool RightDown => _down[KeyCodes.RIGHT_MOUSE];

        /// <summary>Left button pressed this frame.</summary>
        public bool LeftPressed => _pressed[KeyCodes.LEFT_MOUSE];

        /// <summary>Right button pressed this frame.</summary>
        public bool RightPressed => _pressed[KeyCodes.RIGHT_MOUSE];

        /// <summary>Left button released this frame.</summary>
        public bool LeftReleased => _leftReleased;

        /// <summary>Number of typed characters this frame.</summary>
        public int CharCount { get; private set; }

        /// <summary>Typed characters this frame.</summary>
        public ReadOnlySpan<char> Chars => _chars.AsSpan(0, CharCount);

        /// <summary>Key held (raw virtual-key code: text boxes and the key capture only).</summary>
        public bool IsDown(int vk) => vk is >= 0 and < 256 && _down[vk];

        /// <summary>Key pressed this frame, no auto-repeat (raw virtual-key code: text boxes and the key capture only).</summary>
        public bool IsPressed(int vk) => vk is >= 0 and < 256 && _pressed[vk];

        /// <summary>Key pressed or auto-repeated this frame (raw virtual-key code: text editing).</summary>
        public bool IsPressedOrRepeated(int vk) => vk is >= 0 and < 256 && (_pressed[vk] || _repeated[vk]);

        #region Actions (input round B2)

        /// <summary>The action fired this frame (one of its keys went down; see <see cref="KeyMap"/> for modifiers).</summary>
        public bool Pressed(InputAction action) => Hotkeys.Map.Pressed(action, this);

        /// <summary>The action fired this frame or its key auto-repeated (stepping keys).</summary>
        public bool PressedOrRepeated(InputAction action) => Hotkeys.Map.PressedOrRepeated(action, this);

        /// <summary>One of the action's keys is held (with its modifiers).</summary>
        public bool Down(InputAction action) => Hotkeys.Map.Down(action, this);

        /// <summary>How far the action is held, 0–1.</summary>
        public float Axis(InputAction action) => Hotkeys.Map.Axis(action, this);

        bool IKeyState.IsKeyDown(ushort code) =>
            code < 256 ? _down[code] : code == KeyCodes.WHEEL_UP ? Wheel > 0 : code == KeyCodes.WHEEL_DOWN && Wheel < 0;

        bool IKeyState.IsKeyPressed(ushort code) =>
            code < 256 ? _pressed[code] : code == KeyCodes.WHEEL_UP ? Wheel > 0 : code == KeyCodes.WHEEL_DOWN && Wheel < 0;

        bool IKeyState.IsKeyRepeated(ushort code) =>
            code < 256 && _repeated[code];

        float IKeyState.KeyAnalog(ushort code) =>
            code < 256 ? (_down[code] ? 1f : 0f) : ((IKeyState)this).IsKeyPressed(code) ? 1f : 0f;

        #endregion

        #region Message handlers (window thread = game thread)

        public void OnKey(int vk, bool down, bool wasDown)
        {
            if (vk is < 0 or >= 256) { return; }
            if (down)
            {
                if (!wasDown) { _pressed[vk] = true; }
                else { _repeated[vk] = true; }
            }
            _down[vk] = down;
        }

        public void OnChar(char c)
        {
            if (CharCount < _chars.Length) { _chars[CharCount++] = c; }
        }

        public void OnRawMouse(int dx, int dy)
        {
            MouseDeltaX += dx;
            MouseDeltaY += dy;
        }

        public void OnMouseMove(int x, int y) => MousePosition = new Vector2(x, y);

        public void OnWheel(int delta)
        {
            Wheel += delta / 120;
            CancelPointerClicks();
        }

        public void OnLeft(bool down)
        {
            if (!down && _down[KeyCodes.LEFT_MOUSE]) { _leftReleased = true; }
            OnButton(KeyCodes.LEFT_MOUSE, down);
        }

        public void OnRight(bool down) => OnButton(KeyCodes.RIGHT_MOUSE, down);

        /// <summary>
        /// A mouse button (LMB, RMB, MMB, Mouse 4, Mouse 5 by virtual-key code) went down or up.
        /// </summary>
        public void OnButton(ushort code, bool down)
        {
            if (code >= 256) { return; }
            if (code != KeyCodes.LEFT_MOUSE && code != KeyCodes.RIGHT_MOUSE && down) { CancelPointerClicks(); }
            if (down && !_down[code]) { _pressed[code] = true; }
            _down[code] = down;
        }

        #endregion

        /// <summary>
        /// Clears per-frame edges and deltas.
        /// </summary>
        public void EndFrame()
        {
            if (_pointerPositionAfterFrame.HasValue)
            {
                MousePosition = _pointerPositionAfterFrame.Value;
                _pointerPositionAfterFrame = null;
            }
            _pointerEvents.Clear();
            Array.Clear(_pressed);
            Array.Clear(_repeated);
            MouseDeltaX = MouseDeltaY = 0f;
            Wheel = 0;
            _leftReleased = false;
            CharCount = 0;
        }

        /// <summary>
        /// Releases everything (focus lost).
        /// </summary>
        public void ReleaseAll()
        {
            CancelPointerClicks();
            Array.Clear(_down);
            EndFrame();
        }

        /// <summary>
        /// Consumes everything this frame's keys, buttons, wheel and typing did (after the CONTROLS key capture took
        /// one, so the panel doesn't also react to it). Held state is kept.
        /// </summary>
        public void ConsumeFrame()
        {
            CancelPointerClicks();
            Array.Clear(_pressed);
            Array.Clear(_repeated);
            Wheel = 0;
            _leftReleased = false;
            CharCount = 0;
        }

        /// <summary>
        /// Consumes the wheel so nothing else scrolls this frame (an open dropdown took it).
        /// </summary>
        public void ConsumeWheel() => Wheel = 0;

        /// <summary>
        /// Consumes the mouse clicks so nothing else reacts to them this frame.
        /// </summary>
        public void ConsumeClicks()
        {
            CancelPointerClicks();
            _pressed[KeyCodes.LEFT_MOUSE] = _pressed[KeyCodes.RIGHT_MOUSE] = _pressed[KeyCodes.MIDDLE_MOUSE] = false;
            _pressed[KeyCodes.MOUSE4] = _pressed[KeyCodes.MOUSE5] = false;
            _leftReleased = false;
        }
    }
}
