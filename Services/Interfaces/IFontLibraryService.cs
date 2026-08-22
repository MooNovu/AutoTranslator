using AutoTranslator.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface IFontLibraryService
{
    string FontsFolder { get; }
    IReadOnlyList<FontLibraryItem> GetFonts();
    Task<FontImportResult> ImportAsync(
        IEnumerable<string> sourcePaths,
        CancellationToken cancellationToken = default);
    void Delete(string fileName);
}
