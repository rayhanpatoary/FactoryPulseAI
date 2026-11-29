using System.Windows.Threading;

namespace FactoryPulse.Desktop.Services;

public interface IUiDispatcher
{
    Task InvokeAsync(Action action);
}

internal sealed class UiDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public Task InvokeAsync(Action action) => dispatcher.InvokeAsync(action, DispatcherPriority.DataBind).Task;
}
