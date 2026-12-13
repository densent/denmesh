using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace denmesh
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            // Тестовый/быстрый способ добавить виджет: запуск с --ez pin_widget true.
            if (Intent?.GetBooleanExtra("pin_widget", false) == true)
                RequestPinWidget();
        }

        private void RequestPinWidget()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(26))
                return;

            var manager = AppWidgetManager.GetInstance(this);
            if (manager?.IsRequestPinAppWidgetSupported != true)
                return;

            var provider = new ComponentName(
                this,
                Java.Lang.Class.FromType(typeof(Widgets.ScheduleWidgetProvider)));

            manager.RequestPinAppWidget(provider, null, null);
        }
    }
}
