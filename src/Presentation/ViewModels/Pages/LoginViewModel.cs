namespace Presentation.ViewModels.Pages
{
    public class LoginViewModel
    {
        public bool ShowInvalidCredentials { get; private set; }

        public void SetInvalidCredentials(bool value)
        {
            ShowInvalidCredentials = value;
        }
    }
}
