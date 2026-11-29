using AutoTranslator.Models;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface ISettingsService
{
    public AppSettings Settings { get; }
    public Task LoadAsync();
    public Task SaveAsync();
    public Task SaveAsync(AppSettings settings);
}
