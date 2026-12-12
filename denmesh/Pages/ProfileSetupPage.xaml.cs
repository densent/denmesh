using denmesh.Services;

namespace denmesh.Pages
{
    public partial class ProfileSetupPage : ContentPage
    {
        public ProfileSetupPage()
        {
            InitializeComponent();
        }

        private void OnSaveClicked(object? sender, EventArgs e)
        {
            var token = TokenEntry.Text?.Trim();

            if (string.IsNullOrWhiteSpace(token))
            {
                ShowError("Введите токен.");
                return;
            }

            try
            {
                UserProfileService.Save(token);
                ErrorLabel.IsVisible = false;

                if (Window is not null)
                    Window.Page = new AppShell();
            }
            catch (Exception ex)
            {
                ShowError($"Не удалось сохранить данные: {ex.Message}");
            }
        }

        private void ShowError(string message)
        {
            ErrorLabel.Text = message;
            ErrorLabel.IsVisible = true;
        }
    }
}
