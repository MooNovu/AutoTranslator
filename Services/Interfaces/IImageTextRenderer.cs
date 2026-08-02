

using AutoTranslator.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface IImageTextRenderer
{
    public Task DrawTextBlocksAsync(
        string imagePath,
        string outputPath,
        List<MergedBlock> blocks,
        string? fontName = null,
        CancellationToken cancellationToken = default);
}
