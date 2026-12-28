using System.Drawing;

namespace BrainResearchDock
{
    internal enum SphereGestureAction { None, Click, Hold, Drag }

    internal sealed class SphereGesture
    {
        internal const int HoldMilliseconds = 500, DragDistance = 6;
        private enum Phase { Idle, Pressed, Dragging, Held }
        private Phase phase;
        private uint began;
        internal Point Start { get; private set; }
        internal bool Tracking { get { return phase == Phase.Pressed || phase == Phase.Dragging; } }
        internal bool Dragging { get { return phase == Phase.Dragging; } }
        internal void Begin(Point position, uint timestamp) { Start = position; began = timestamp; phase = Phase.Pressed; }
        internal void Cancel() { phase = Phase.Idle; }
        internal void Move(Point position)
        {
            long dx = (long)position.X - Start.X, dy = (long)position.Y - Start.Y;
            if (phase == Phase.Pressed && dx * dx + dy * dy > DragDistance * DragDistance) phase = Phase.Dragging;
        }
        internal bool TryHold(Point position, uint timestamp)
        {
            Move(position);
            if (phase != Phase.Pressed || unchecked(timestamp - began) < HoldMilliseconds) return false;
            phase = Phase.Held; return true;
        }
        internal SphereGestureAction End(Point position, uint timestamp)
        {
            Move(position);
            var result = phase == Phase.Dragging ? SphereGestureAction.Drag : phase == Phase.Pressed ?
                (unchecked(timestamp - began) >= HoldMilliseconds ? SphereGestureAction.Hold : SphereGestureAction.Click) : SphereGestureAction.None;
            Cancel(); return result;
        }
    }
}
