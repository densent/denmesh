using System;
using System.Collections.Generic;
using System.Globalization;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace denmesh.Widgets
{
    /// <summary>
    /// Виджет расписания на день: текущий урок слева, список уроков дня справа.
    /// Дизайн в стиле «Minimal Mono»: тёмная карта, фиолетовый акцент,
    /// кольцо обратного отсчёта до конца урока.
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
        Intent.ActionTimezoneChanged
    })]
    [MetaData("android.appwidget.provider", Resource = "@xml/schedule_widget_info")]
    [Register("com/companyname/denmesh/ScheduleWidgetProvider")]
    public sealed class ScheduleWidgetProvider : AppWidgetProvider
    {
        public const string ActionRefresh = "com.companyname.denmesh.widget.REFRESH";

        private const string WidgetComponent = "com.companyname.denmesh.ScheduleWidgetProvider";

        public override void OnUpdate(
            Context? context,
            AppWidgetManager? appWidgetManager,
            int[]? appWidgetIds)
        {
            if (context is null || appWidgetManager is null || appWidgetIds is null)
                return;

            foreach (var appWidgetId in appWidgetIds)
                UpdateWidget(context, appWidgetManager, appWidgetId);
        }

        public override void OnReceive(Context? context, Intent? intent)
        {
            base.OnReceive(context, intent);

            if (context is null || intent is null)
                return;

            if (intent.Action is not (ActionRefresh
                or Intent.ActionBootCompleted
                or Intent.ActionTimeChanged
                or Intent.ActionTimezoneChanged))
            {
                return;
            }

            var manager = AppWidgetManager.GetInstance(context);
            if (manager is null)
                return;

            var component = new ComponentName(context, WidgetComponent);
            var ids = manager.GetAppWidgetIds(component);
            if (ids is { Length: > 0 })
                OnUpdate(context, manager, ids);
        }

        private static void UpdateWidget(
            Context context,
            AppWidgetManager manager,
            int appWidgetId)
        {
            var packageName = context.PackageName ?? string.Empty;
            var views = new RemoteViews(packageName, Resource.Layout.widget_schedule);

            var day = WidgetSchedule.Load(context);
            var now = WidgetSchedule.PreviewNow ?? DateTime.Now;
            var state = WidgetSchedule.BuildState(day, now);

            // Дата: ВТ, 15 ДЕК
            if (day is not null)
            {
                var dateText = FormatDateRu(day.Date);
                views.SetTextViewText(Resource.Id.date_text, dateText);
            }
            else
            {
                views.SetTextViewText(Resource.Id.date_text, string.Empty);
            }

            // Чип «СЕЙЧАС» — только если есть текущий урок
            var hasCurrent = state.CurrentIndex >= 0;
            views.SetViewVisibility(
                Resource.Id.status_chip,
                hasCurrent ? ViewStates.Visible : ViewStates.Gone);

            views.SetTextViewText(Resource.Id.subject_text, state.SubjectText);

            // Время и кабинет текущего урока
            if (hasCurrent && state.Lessons.Count > state.CurrentIndex)
            {
                var lesson = state.Lessons[state.CurrentIndex];
                var start = WidgetSchedule.ShortTime(lesson.Start);
                var finish = WidgetSchedule.ShortTime(lesson.Finish);
                var room = WidgetSchedule.RoomNumber(lesson.Room);
                var timeRoom = string.IsNullOrEmpty(room)
                    ? $"{start} — {finish}"
                    : $"{start} — {finish}  •  Каб. {room}";
                views.SetTextViewText(Resource.Id.time_room_text, timeRoom);
                views.SetViewVisibility(Resource.Id.time_room_text, ViewStates.Visible);
            }
            else
            {
                views.SetTextViewText(Resource.Id.time_room_text, string.Empty);
                views.SetViewVisibility(Resource.Id.time_room_text, ViewStates.Gone);
            }

            views.SetTextViewText(Resource.Id.minutes_text, state.MinutesText);
            views.SetTextViewText(Resource.Id.minutes_caption, "До конца урока");
            views.SetViewVisibility(
                Resource.Id.minutes_caption,
                hasCurrent ? ViewStates.Visible : ViewStates.Gone);
            views.SetProgressBar(Resource.Id.time_progress, 100, state.Progress, false);

            views.RemoveAllViews(Resource.Id.lesson_list);

            var accent = Android.Graphics.Color.ParseColor("#B066FF");
            var textPrimary = Android.Graphics.Color.ParseColor("#FFFFFF");
            var textSecondary = Android.Graphics.Color.ParseColor("#8A8A92");

            for (var i = 0; i < state.Lessons.Count; i++)
            {
                var lesson = state.Lessons[i];
                var isCurrent = i == state.CurrentIndex;
                var row = new RemoteViews(
                    packageName,
                    isCurrent
                        ? Resource.Layout.widget_lesson_row_current
                        : Resource.Layout.widget_lesson_row);

                row.SetTextViewText(Resource.Id.lesson_number, $"{i + 1}.");
                row.SetTextViewText(Resource.Id.lesson_subject, WidgetSchedule.ShortSubject(lesson.Subject));
                row.SetTextViewText(Resource.Id.lesson_time, WidgetSchedule.ShortTime(lesson.Start));

                row.SetTextColor(Resource.Id.lesson_number,
                    isCurrent ? accent : textSecondary);
                row.SetTextColor(Resource.Id.lesson_subject,
                    isCurrent ? textPrimary : textPrimary);
                row.SetTextColor(Resource.Id.lesson_time,
                    isCurrent ? textSecondary : textSecondary);

                views.AddView(Resource.Id.lesson_list, row);
            }

            var launchIntent = new Intent(context, typeof(global::denmesh.MainActivity));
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

        private static string FormatDateRu(DateOnly date)
        {
            var dow = date.DayOfWeek switch
            {
                DayOfWeek.Monday => "ПН",
                DayOfWeek.Tuesday => "ВТ",
                DayOfWeek.Wednesday => "СР",
                DayOfWeek.Thursday => "ЧТ",
                DayOfWeek.Friday => "ПТ",
                DayOfWeek.Saturday => "СБ",
                DayOfWeek.Sunday => "ВС",
                _ => "??"
            };
            return $"{dow}, {date.Day:D2} ДЕК";
        }
    }
}
