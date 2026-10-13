using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows;

namespace GitMyWay.ViewModels;

/// <summary>
/// Base for every GitMyWay view model. Adds the dispatcher helpers the app relies on
/// on top of the toolkit's <see cref="ObservableObject"/>.
/// </summary>
public abstract class AppVm : ObservableObject
{
    protected static void RunAsync(Action action) => Application.Current.Dispatcher.InvokeAsync(action);

    protected static void RunByUI(Action action) => Application.Current.Dispatcher.Invoke(action);
}
