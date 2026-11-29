using System.Collections.Generic;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface IFilePicker
{
    Task<IReadOnlyList<string>> PickFontFilesAsync();
    Task<IReadOnlyList<string>> PickPageImagesAsync(string title);
}
