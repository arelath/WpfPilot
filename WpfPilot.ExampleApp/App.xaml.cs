namespace WpfPilot.ExampleApp;

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
	private const string SplashScreenArgument = "--splash-screen";
	private const string SplashScreenDelayArgument = "--splash-screen-delay-ms";
	private const int DefaultSplashScreenDelayMs = 2_000;
	private Window? splashScreen;
	private DispatcherTimer? splashScreenTimer;

	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);

		if (ShouldShowSplashScreen(e.Args))
		{
			ShowSplashScreen();
			splashScreenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(GetSplashScreenDelayMs(e.Args)) };
			splashScreenTimer.Tick += (_, _) =>
			{
				splashScreenTimer.Stop();
				ShowMainWindow();
			};
			splashScreenTimer.Start();
		}
		else
		{
			ShowMainWindow();
		}
	}

	private void ShowSplashScreen()
	{
		splashScreen = new Window
		{
			Title = "ExampleApp Splash",
			Width = 420,
			Height = 280,
			WindowStartupLocation = WindowStartupLocation.CenterScreen,
			WindowStyle = WindowStyle.None,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false,
			Topmost = true,
			Content = CreateSplashScreenContent(),
		};

		splashScreen.Show();
	}

	private void ShowMainWindow()
	{
		var mainWindow = new MainWindow();
		MainWindow = mainWindow;
		ShutdownMode = ShutdownMode.OnMainWindowClose;
		if (splashScreen is not null)
		{
			mainWindow.ContentRendered += (_, _) =>
			{
				splashScreen.Close();
				splashScreen = null;
			};
		}

		mainWindow.Show();
	}

	private static Grid CreateSplashScreenContent()
	{
		var grid = new Grid
		{
			Background = Brushes.White,
		};

		grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
		grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

		var image = new Image
		{
			Source = new BitmapImage(new Uri("pack://application:,,,/SplashScreen.png")),
			Stretch = Stretch.Uniform,
			Margin = new Thickness(32),
		};
		Grid.SetRow(image, 0);
		grid.Children.Add(image);

		var text = new TextBlock
		{
			Text = "Loading ExampleApp...",
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0, 0, 0, 24),
		};
		Grid.SetRow(text, 1);
		grid.Children.Add(text);

		return grid;
	}

	private static bool ShouldShowSplashScreen(string[] args)
	{
		foreach (var arg in args)
		{
			if (string.Equals(arg, SplashScreenArgument, StringComparison.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}

	private static int GetSplashScreenDelayMs(string[] args)
	{
		for (var i = 0; i < args.Length - 1; i++)
		{
			if (!string.Equals(args[i], SplashScreenDelayArgument, StringComparison.OrdinalIgnoreCase))
				continue;

			if (int.TryParse(args[i + 1], out var delayMs) && delayMs >= 0)
				return delayMs;
		}

		return DefaultSplashScreenDelayMs;
	}
}
