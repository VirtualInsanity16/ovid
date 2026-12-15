using Foundation;
using UIKit;

namespace Ovid.iOS;

[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions) => true;

    public override UISceneConfiguration GetConfiguration(UIApplication application, UISceneSession connectingSceneSession, UISceneConnectionOptions options)
        => new("Default Configuration", connectingSceneSession.Role);
}

/// <summary>Creates the one full-screen window and saves the page whenever iOS might close the app.</summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    private EditorViewController? _editor;

    [Export("window")]
    public UIWindow? Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene) return;
        _editor = new EditorViewController();
        Window = new UIWindow(windowScene)
        {
            RootViewController = _editor,
            OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark,
            TintColor = Theme.Green,
        };
        Window.MakeKeyAndVisible();
    }

    // iOS gives no warning before it closes a backgrounded app, so save on the way out.
    [Export("sceneWillResignActive:")]
    public void WillResignActive(UIScene scene) => _editor?.SaveBeforeLeaving();

    [Export("sceneDidEnterBackground:")]
    public void DidEnterBackground(UIScene scene) => _editor?.SaveBeforeLeaving();
}
