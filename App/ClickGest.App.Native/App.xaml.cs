namespace ClickGest.App.Native;

public partial class NativeApp : Application
{
    public NativeApp()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new MainPage()) { Title = "ClickGest" };
    }
}
