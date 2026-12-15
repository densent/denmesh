using Android.App;
using Android.Appwidget;
using Android.Content;

namespace denmesh.Widgets
{
    /// <summary>
    /// Точка входа для общих сервисов приложения: обновление и закрепление виджета.
    /// </summary>
    internal static class WidgetBridge
    {
        public static void RequestUpdate()
        {
            var context = Android.App.Application.Context;
            if (context is null)
                return;

            ScheduleWidgetProvider.RefreshAll(context);
        }

        public static bool TryPin()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(26))
                return false;

            try
            {
                var context = Android.App.Application.Context;
                if (context is null)
                    return false;

                var manager = AppWidgetManager.GetInstance(context);
                if (manager is null || !manager.IsRequestPinAppWidgetSupported)
                    return false;

                var provider = new ComponentName(
                    context,
                    Java.Lang.Class.FromType(typeof(ScheduleWidgetProvider)));

                return manager.RequestPinAppWidget(provider, null, null);
            }
            catch
            {
                return false;
            }
        }
    }
}
