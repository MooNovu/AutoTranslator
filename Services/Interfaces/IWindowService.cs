using AutoTranslator.Models;
using Avalonia.Controls;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface IWindowService
{
    public Task<Project?> OpenNewProjectDialogAsync();
    public Task<TResult?> ShowDialogAsync<TWindow, TViewModel, TResult>(TViewModel vm) where TWindow : Window, new();
}
