using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FactoryPulse.Desktop.Models;
using FactoryPulse.Desktop.Services;
using FactoryPulse.Desktop.ViewModels;
using Xunit;

namespace FactoryPulse.Desktop.UnitTests;

public sealed class DesktopUiSmokeTests
{
    public static bool InteractiveDesktop =>
        Environment.UserInteractive && Environment.GetEnvironmentVariable("FACTORYPULSE_DESKTOP_UI_TESTS") == "1";

    [Fact(Skip = "Requires an interactive Windows desktop and FACTORYPULSE_DESKTOP_UI_TESTS=1.", SkipUnless = nameof(InteractiveDesktop))]
    public async Task ShowsMachinesNavigatesLocalizesAndHandlesOffline()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            _ = application.Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await ExerciseWindowAsync(application);
                    completion.SetResult();
                }
                catch (Exception error)
                {
                    completion.SetException(error);
                }
                finally
                {
                    application.Shutdown();
                }
            });
            application.Run();
        })
        {
            IsBackground = true,
            Name = "WPF smoke test"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    private static async Task ExerciseWindowAsync(System.Windows.Application application)
    {
        var fixture = new MonitoringFixture();
        await using ShellViewModel shell = fixture.CreateShell(new UiDispatcher(application.Dispatcher));
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/FactoryPulse.Desktop;component/Resources/Theme.xaml", UriKind.Relative)
        });
        application.Resources["Labels"] = shell.Labels;
        var window = new MainWindow(shell);
        window.Show();
        try
        {
            Assert.True(window.IsVisible);
            await shell.RefreshCommand.ExecuteAsync(null);
            await RenderAsync(window);
            var grid = Find<DataGrid>(window, "MachineGrid");
            Assert.Single(grid.Items);
            Assert.Contains(Descendants(grid).OfType<TextBlock>(), text => text.Text == "CNC-021");

            SelectPage(window, DesktopPage.Details);
            await shell.ReloadViewCommand.ExecutionTask!;
            await RenderAsync(window);
            Assert.Equal("Machine details", Find<TextBlock>(window, "PageTitle").Text);
            Assert.Contains(Descendants(window).OfType<FactoryPulse.Desktop.Views.TelemetryChart>(),
                chart => chart.Samples.Count > 0);

            SelectPage(window, DesktopPage.Alarms);
            await shell.ReloadViewCommand.ExecutionTask!;
            await RenderAsync(window);
            Assert.Single(Find<DataGrid>(window, "AlarmGrid").Items);

            SelectPage(window, DesktopPage.Settings);
            await RenderAsync(window);
            Invoke(Find<Button>(window, "ChooseGerman"));
            await RenderAsync(window);
            Assert.Equal("Einstellungen", Find<TextBlock>(window, "PageTitle").Text);

            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            await RenderAsync(window);
            Assert.InRange(window.ActualWidth, window.MinWidth, window.MinWidth + 1);
            Assert.True(Find<Button>(window, "ChooseGerman").IsVisible);

            fixture.Session = _ => Task.FromException<SessionUser>(new HttpRequestException());
            Invoke(Find<Button>(window, "Refresh"));
            await RenderAsync(window);
            await shell.RefreshCommand.ExecutionTask!;
            await RenderAsync(window);
            Assert.Equal("Getrennt", Find<TextBlock>(window, "BackendState").Text);
            Assert.Contains("nicht erreichbar", Find<TextBlock>(window, "OperationMessage").Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    private static void SelectPage(Window window, DesktopPage page)
    {
        var navigation = Find<ListBox>(window, "Navigation");
        AutomationPeer item = new ListBoxAutomationPeer(navigation).GetChildren()![(int)page];
        var selection = (ISelectionItemProvider)item.GetPattern(PatternInterface.SelectionItem);
        selection.Select();
    }

    private static void Invoke(Button button)
    {
        var invocation = (IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke);
        invocation.Invoke();
    }

    private static async Task RenderAsync(Window window)
    {
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
    }

    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject =>
        Assert.Single(Descendants(root).OfType<T>(), element => AutomationProperties.GetAutomationId(element) == id);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (DependencyObject grandchild in Descendants(child))
            {
                yield return grandchild;
            }
        }
    }
}
