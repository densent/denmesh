using System;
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
    /// Виджет расписания на день: текущий/следующий урок слева,
    /// список уроков дня справа.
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

            views.SetTextViewText(Resource.Id.room_text, state.RoomText);
            views.SetViewVisibility(
                Resource.Id.room_text,
                state.HasRoom ? ViewStates.Visible : ViewStates.Gone);

            views.SetTextViewText(Resource.Id.lesson_number_text, state.LessonNumberText);
            views.SetViewVisibility(
                Resource.Id.lesson_number_text,
                state.CurrentIndex >= 0 ? ViewStates.Visible : ViewStates.Gone);

            views.SetTextViewText(Resource.Id.subject_text, state.SubjectText);
            views.SetTextViewText(Resource.Id.minutes_text, state.MinutesText);
            views.SetProgressBar(Resource.Id.time_progress, 100, state.Progress, false);

            views.SetTextViewText(Resource.Id.next_text, state.NextText);
            var nextVisibility = state.HasNext ? ViewStates.Visible : ViewStates.Gone;
            views.SetViewVisibility(Resource.Id.next_caption, nextVisibility);
            views.SetViewVisibility(Resource.Id.next_icon, nextVisibility);
            views.SetViewVisibility(Resource.Id.next_text, nextVisibility);

            views.RemoveAllViews(Resource.Id.lesson_list);

            var fontSize = state.Lessons.Count > 7 ? 12f : 13f;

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
                row.SetTextViewTextSize(Resource.Id.lesson_number, (int)ComplexUnitType.Sp, fontSize);
                row.SetTextViewTextSize(Resource.Id.lesson_subject, (int)ComplexUnitType.Sp, fontSize);

                var color = isCurrent
                    ? Android.Graphics.Color.ParseColor("#FF3B5C")
                    : Android.Graphics.Color.ParseColor("#F2F2F4");

                row.SetTextColor(Resource.Id.lesson_number, color);
                row.SetTextColor(Resource.Id.lesson_subject, color);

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
    }
}
