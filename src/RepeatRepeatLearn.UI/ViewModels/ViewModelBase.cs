using CommunityToolkit.Mvvm.ComponentModel;

namespace RepeatRepeatLearn.UI.ViewModels;

public abstract class ViewModelBase : ObservableObject;

/// <summary>A page that shows learning progress and shows it again when it changed.</summary>
public interface IProgressPage
{
    void RefreshProgress();
}
