using System;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidBitmap = Android.Graphics.Bitmap;
using AndroidCanvas = Android.Graphics.Canvas;
using AndroidColor = Android.Graphics.Color;
using AndroidPaint = Android.Graphics.Paint;
using AndroidPaintFlags = Android.Graphics.PaintFlags;
using AndroidRectF = Android.Graphics.RectF;

namespace denmesh.Widgets
{
    /// <summary>
    /// Домашний виджет расписания на день: текущий урок слева, список уроков дня справа.
    /// Тёмная «стеклянная» карточка с фиолетовым акцентом, кольцом и полосой обратного отсчёта.
    /// </summary>
    [BroadcastReceiver(
        Name = "com.companyname.denmesh.ScheduleWidgetProvider",
        Exported = true,
        Label = "Расписание")]
    [IntentFilter(new[]
    {
        AppWidgetManager.ActionAppwidgetUpdate,
        Intent.ActionBootCompleted,
        Intent.ActionTimeChanged,
        Intent.ActionTimezoneChanged,
        Intent.ActionDateChanged
    })]
    [MetaData("android.appwidget.provider", Resource = "@xml/schedule_widget_info")]
    [Register("com/companyname/denmesh/ScheduleWidgetProvider")]
    public sealed class ScheduleWidgetProvider : AppWidgetProvider
    {
        public const string ActionRefresh = "com.companyname.denmesh.widget.REFRESH";
        public const string ActionTick = "com.companyname.denmesh.widget.TICK";

        private const string WidgetComponent = "com.companyname.denmesh.ScheduleWidgetProvider";
        private const int TickRequestCode = 4701;

        public override void OnUpdate(
            Context? context,
            AppWidgetManager? appWidgetManager,
            int[]? appWidgetIds)
        {
            if (context is null || appWidgetManager is null || appWidgetIds is null
                || appWidgetIds.Length == 0)
            {
                return;
            }

            var now = WidgetSchedule.GetNow();
            var day = WidgetSchedule.Load(context, now);

            foreach (var appWidgetId in appWidgetIds)
                UpdateWidget(context, appWidgetManager, appWidgetId, day, now);

            ScheduleNextTick(context);
        }

        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context is null || intent is null)
            {
                base.OnReceive(context, intent);
                return;
            }

            var action = intent.Action;
            var isWidgetEvent = action == ActionRefresh
                || action == ActionTick
                || action == Intent.ActionBootCompleted
                || action == Intent.ActionTimeChanged
                || action == Intent.ActionTimezoneChanged
                || action == Intent.ActionDateChanged;

            if (!isWidgetEvent)
            {
                base.OnReceive(context, intent);
                return;
            }

            RefreshAll(context);
        }

        /// <summary>
        /// Перерисовывает все экземпляры виджета. Вызывается также приложением
        /// после загрузки расписания и при возврате на главный экран.
        /// </summary>
        public static void RefreshAll(Context context)
        {
            try
            {
                var manager = AppWidgetManager.GetInstance(context);
                if (manager is null)
                    return;

                var ids = manager.GetAppWidgetIds(new ComponentName(context, WidgetComponent));
                if (ids is null || ids.Length == 0)
                    return;

                var now = WidgetSchedule.GetNow();
                var day = WidgetSchedule.Load(context, now);

                foreach (var appWidgetId in ids)
                    UpdateWidget(context, manager, appWidgetId, day, now);

                ScheduleNextTick(context);
            }
            catch
            {
                // Сбой обновления виджета не должен ронять приложение.
            }
        }

        private static void UpdateWidget(
            Context context,
            AppWidgetManager manager,
            int appWidgetId,
            WidgetDay? day,
            DateTimeOffset now)
        {
            var packageName = context.PackageName ?? string.Empty;
            var views = new RemoteViews(packageName, Resource.Layout.widget_schedule);
            var state = WidgetSchedule.BuildState(day, now);

            views.SetTextViewText(Resource.Id.date_text, state.DateText);
            views.SetTextViewText(Resource.Id.subject_text, state.SubjectText);
            views.SetTextViewTextSize(
                Resource.Id.subject_text,
                (int)ComplexUnitType.Sp,
                SubjectTextSize(state.SubjectText));

            // Чип состояния и блок «время · кабинет» показываем только когда есть уроки.
            views.SetViewVisibility(
                Resource.Id.status_chip,
                state.HasLessons ? ViewStates.Visible : ViewStates.Gone);
            views.SetViewVisibility(
                Resource.Id.meta_row,
                state.HasLessons && !string.IsNullOrEmpty(state.TimeText)
                    ? ViewStates.Visible
                    : ViewStates.Gone);
            views.SetViewVisibility(
                Resource.Id.countdown_row,
                state.HasLessons ? ViewStates.Visible : ViewStates.Gone);

            if (state.HasLessons)
            {
                views.SetTextViewText(Resource.Id.status_text, state.StatusText);
                views.SetTextViewText(Resource.Id.time_text, state.TimeText);
                views.SetTextViewText(Resource.Id.room_text, state.RoomText);
                views.SetViewVisibility(
                    Resource.Id.room_divider,
                    state.HasRoom ? ViewStates.Visible : ViewStates.Gone);
                views.SetViewVisibility(
                    Resource.Id.room_icon,
                    state.HasRoom ? ViewStates.Visible : ViewStates.Gone);
                views.SetViewVisibility(
                    Resource.Id.room_text,
                    state.HasRoom ? ViewStates.Visible : ViewStates.Gone);

                views.SetTextViewText(Resource.Id.minutes_text, state.MinutesText);
                views.SetTextViewTextSize(
                    Resource.Id.minutes_text,
                    (int)ComplexUnitType.Sp,
                    state.MinutesText.Length >= 3 ? 17f : 21f);
                views.SetTextViewText(Resource.Id.minutes_caption, state.CaptionText);

                // Кольцо прогресса рисуем в bitmap: стандартный ProgressBar с ring-shape
                // нестабильно отображается на части лаунчеров.
                var ring = BuildRingBitmap(context, state.Progress);
                if (ring is not null)
                    views.SetImageViewBitmap(Resource.Id.time_ring, ring);
                else
                    views.SetImageViewResource(Resource.Id.time_ring, Resource.Drawable.widget_ring_preview);

                views.SetProgressBar(Resource.Id.lesson_progress, 100, state.Progress, false);
            }

            views.RemoveAllViews(Resource.Id.lesson_list);

            foreach (var lesson in state.Lessons)
            {
                var row = lesson.IsCurrent
                    ? new RemoteViews(packageName, Resource.Layout.widget_lesson_row_current)
                    : new RemoteViews(packageName, Resource.Layout.widget_lesson_row);

                row.SetTextViewText(Resource.Id.lesson_subject, lesson.Subject);
                row.SetTextViewText(Resource.Id.lesson_time, lesson.TimeText);

                if (!lesson.IsCurrent)
                {
                    row.SetTextViewText(Resource.Id.lesson_number, lesson.NumberText);
                    row.SetImageViewResource(
                        Resource.Id.lesson_status,
                        lesson.IsDone
                            ? Resource.Drawable.widget_ic_lesson_done
                            : Resource.Drawable.widget_ic_lesson_upcoming);
                }

                views.AddView(Resource.Id.lesson_list, row);
            }

            var hasRows = state.Lessons.Count > 0;
            views.SetViewVisibility(
                Resource.Id.lesson_list,
                hasRows ? ViewStates.Visible : ViewStates.Gone);
            views.SetViewVisibility(
                Resource.Id.empty_state,
                hasRows ? ViewStates.Gone : ViewStates.Visible);

            if (!hasRows)
                views.SetTextViewText(Resource.Id.empty_text, state.EmptyText);

            var launchIntent = new Intent(context, typeof(MainActivity));
            launchIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);

            var pendingIntent = PendingIntent.GetActivity(
                context,
                0,
                launchIntent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

            if (pendingIntent is not null)
                views.SetOnClickPendingIntent(Resource.Id.widget_root, pendingIntent);

            manager.UpdateAppWidget(appWidgetId, views);
        }

        /// <summary>
        /// Рисует кольцо обратного отсчёта: тёмная дорожка и фиолетовая дуга прогресса.
        /// </summary>
        private static AndroidBitmap? BuildRingBitmap(Context context, int progress)
        {
            try
            {
                var density = context.Resources?.DisplayMetrics?.Density ?? 1f;
                var size = Math.Max(1, (int)Math.Round(54f * density));
                var center = size / 2f;
                var radius = center - 4.5f * density;

                var bitmap = AndroidBitmap.CreateBitmap(size, size, AndroidBitmap.Config.Argb8888!);
                if (bitmap is null)
                    return null;

                using var canvas = new AndroidCanvas(bitmap);

                using var trackPaint = new AndroidPaint(AndroidPaintFlags.AntiAlias);
                trackPaint.SetStyle(AndroidPaint.Style.Stroke);
                trackPaint.StrokeWidth = 4.5f * density;
                trackPaint.StrokeCap = AndroidPaint.Cap.Round;
                trackPaint.Color = AndroidColor.ParseColor("#2C2941");
                canvas.DrawCircle(center, center, radius, trackPaint);

                var value = Math.Clamp(progress, 0, 100);
                if (value > 0)
                {
                    using var progressPaint = new AndroidPaint(AndroidPaintFlags.AntiAlias);
                    progressPaint.SetStyle(AndroidPaint.Style.Stroke);
                    progressPaint.StrokeWidth = 5.5f * density;
                    progressPaint.StrokeCap = AndroidPaint.Cap.Round;
                    progressPaint.Color = AndroidColor.ParseColor("#9B7FFA");

                    if (value >= 100)
                    {
                        canvas.DrawCircle(center, center, radius, progressPaint);
                    }
                    else
                    {
                        using var rect = new AndroidRectF(
                            center - radius,
                            center - radius,
                            center + radius,
                            center + radius);
                        canvas.DrawArc(rect, -90f, 360f * value / 100f, false, progressPaint);
                    }
                }

                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        private static float SubjectTextSize(string text)
        {
            var length = text.Length;

            return length switch
            {
                <= 10 => 24f,
                <= 12 => 20.5f,
                <= 14 => 17.5f,
                <= 16 => 15.5f,
                <= 17 => 14f,
                _ => 13f
            };
        }

        /// <summary>
        /// Ставит следующий тик на ближайшую минуту, чтобы обратный отсчёт
        /// и подсветка текущего урока обновлялись без открытия приложения.
        /// </summary>
        private static void ScheduleNextTick(Context context)
        {
            try
            {
                var manager = AppWidgetManager.GetInstance(context);
                if (manager is null)
                    return;

                var ids = manager.GetAppWidgetIds(new ComponentName(context, WidgetComponent));
                if (ids is null || ids.Length == 0)
                    return;

                if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarmManager)
                    return;

                var intent = new Intent(context, typeof(ScheduleWidgetProvider));
                intent.SetAction(ActionTick);

                var pendingIntent = PendingIntent.GetBroadcast(
                    context,
                    TickRequestCode,
                    intent,
                    PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

                if (pendingIntent is null)
                    return;

                var now = DateTimeOffset.Now;
                var nextMinute = new DateTimeOffset(
                        now.Year,
                        now.Month,
                        now.Day,
                        now.Hour,
                        now.Minute,
                        0,
                        now.Offset)
                    .AddMinutes(1)
                    .AddMilliseconds(500);

                if (OperatingSystem.IsAndroidVersionAtLeast(23))
                    alarmManager.SetAndAllowWhileIdle(AlarmType.Rtc, nextMinute.ToUnixTimeMilliseconds(), pendingIntent);
                else
                    alarmManager.Set(AlarmType.Rtc, nextMinute.ToUnixTimeMilliseconds(), pendingIntent);
            }
            catch
            {
                // Будильник — вспомогательный механизм; периодическое обновление
                // системы всё равно перерисует виджет.
            }
        }
    }
}
