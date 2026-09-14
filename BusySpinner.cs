using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// A small turning arc, shown wherever something has been asked for and the space its
    /// answer will fill is already on screen.
    ///
    /// It turns itself from code rather than being turned by a storyboard declared in a
    /// style. A storyboard that names the shape it animates has to find that name in the name
    /// scope of whatever raised the event that started it, and a chooser shows its list in a
    /// popup, which keeps a name scope of its own. The name was not there to be found, so
    /// opening a chooser brought the whole application down. Nothing here is looked up by
    /// name, so there is no scope for it to be missing from.
    ///
    /// It also stops as soon as it is not being shown. An endlessly repeating animation goes
    /// on keeping time after the row it belongs to has been hidden or thrown away, and there
    /// is nothing to be gained from turning an arc nobody can see.
    /// </summary>
    public sealed class BusySpinner : Control
    {
        private static readonly Geometry Arc = BuildArc();

        private readonly RotateTransform _rotation = new RotateTransform();
        private bool _turning;

        public BusySpinner()
        {
            Width = 13;
            Height = 13;
            Focusable = false;
            IsTabStop = false;

            // Held as its own instance, and never shared or frozen, which is what makes it
            // something an animation can move.
            RenderTransformOrigin = new Point(0.5, 0.5);
            RenderTransform = _rotation;

            Loaded += (_, _) => Reconsider();
            Unloaded += (_, _) => Stop();
            IsVisibleChanged += (_, _) => Reconsider();
        }

        private static Geometry BuildArc()
        {
            // Not quite a closed circle: the gap is what makes the turning visible.
            var arc = Geometry.Parse("M 6.5,1.2 A 5.3,5.3 0 1 1 1.2,6.5");
            arc.Freeze();
            return arc;
        }

        private void Reconsider()
        {
            if (IsLoaded && IsVisible)
            {
                Start();
            }
            else
            {
                Stop();
            }
        }

        private void Start()
        {
            if (_turning)
            {
                return;
            }

            _turning = true;

            // Drawn again on the way in, so it picks up the colour of the theme in force now
            // rather than the one that applied the last time it was on screen.
            InvalidateVisual();

            _rotation.BeginAnimation(
                RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(0.9)))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                });
        }

        private void Stop()
        {
            if (!_turning)
            {
                return;
            }

            _turning = false;
            _rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            _rotation.Angle = 0;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);

            if (Foreground == null)
            {
                return;
            }

            var pen = new Pen(Foreground, 1.7)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };

            if (pen.CanFreeze)
            {
                pen.Freeze();
            }

            drawingContext.DrawGeometry(null, pen, Arc);
        }
    }
}
