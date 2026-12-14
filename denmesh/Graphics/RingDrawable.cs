using Microsoft.Maui.Graphics;

namespace denmesh.Graphics
{
    /// <summary>
    /// Тонкое кольцо прогресса для карточек расписания.
    /// </summary>
    public sealed class RingDrawable : IDrawable
    {
        public double Progress { get; set; }

        public Color TrackColor { get; set; } = Color.FromArgb("#26232F");

        public Color ProgressColor { get; set; } = Color.FromArgb("#A98BFF");

        public float StrokeWidth { get; set; } = 6f;

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var size = MathF.Min(dirtyRect.Width, dirtyRect.Height);

            if (size <= 0)
                return;

            var stroke = MathF.Max(1f, StrokeWidth);
            var inset = stroke / 2f;

            var rect = new RectF(
                dirtyRect.X + ((dirtyRect.Width - size) / 2f) + inset,
                dirtyRect.Y + ((dirtyRect.Height - size) / 2f) + inset,
                size - stroke,
                size - stroke);

            canvas.StrokeSize = stroke;
            canvas.StrokeLineCap = LineCap.Round;

            canvas.StrokeColor = TrackColor;
            canvas.DrawEllipse(rect);

            var progress = Math.Clamp(Progress, 0d, 1d);

            if (progress <= 0.001)
                return;

            canvas.StrokeColor = ProgressColor;

            if (progress >= 0.999)
            {
                canvas.DrawEllipse(rect);
                return;
            }

            var sweep = (float)(progress * 360d);
            canvas.DrawArc(rect, -90f, -90f + sweep, true, false);
        }
    }
}
