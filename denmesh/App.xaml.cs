using denmesh.Pages;
using denmesh.Services;

namespace denmesh
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            Page rootPage = UserProfileService.HasValidProfile
                ? new AppShell()
                : new NavigationPage(new ProfileSetupPage());

            return new Window(rootPage);
        }
    }
}