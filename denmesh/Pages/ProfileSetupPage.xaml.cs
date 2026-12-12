using denmesh.Services;

namespace denmesh.Pages
{
    public partial class ProfileSetupPage : ContentPage
    {
        private const string TokenUrl =
            "https://school.mos.ru/?backUrl=https%3A%2F%2Fschool.mos.ru%2Fv2%2Ftoken%2Frefresh%3FroleId%3D1%26subsystem%3D2";

        public ProfileSetupPage()
        {
            InitializeComponent();
        }

        private async void OnGetTokenTapped(object? sender, TappedEventArgs e)
        {
            try
            {
                await Launcher.Default.OpenAsync(new Uri(TokenUrl));
            }
            catch (Exception ex)
            {
                ShowError($"Не удалось открыть ссылку: {ex.Message}");
            }
        }

        private async void OnSaveClicked(object? sender, EventArgs e)
        {
            var token = TokenEntry.Text?.Trim();

            if (string.IsNullOrWhiteSpace(token))
            {
                ShowError("Введите токен.");
                return;
            }

            SetBusy(true);
            ErrorLabel.IsVisible = false;

            try
            {
                var validation = await TokenValidationService.ValidateAsync(token);

                if (!validation.IsValid)
                {
                    var errorPage = new TokenErrorPage(
                        validation.Code,
                        validation.StatusCode,
                        validation.Title,
                        validation.Message);

                    if (Navigation.NavigationStack.Count > 0)
                    {
                        await Navigation.PushAsync(errorPage);
                    }
                    else if (Window is not null)
                    {
                        Window.Page = new NavigationPage(errorPage);
                    }

                    return;
                }

                UserProfileService.Save(token);

                if (Window is not null)
                    Window.Page = new AppShell();
            }
            catch (Exception ex)
            {
                ShowError($"Не удалось сохранить данные: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool isBusy)
        {
            SaveButton.IsEnabled = !isBusy;
            CheckingPanel.IsVisible = isBusy;
            CheckingIndicator.IsRunning = isBusy;
        }

        private void ShowError(string message)
        {
            ErrorLabel.Text = message;
            ErrorLabel.IsVisible = true;
        }
    }
}
