namespace AutoTranslator.Models;

public sealed record FontLibraryItem(string FileName, string FamilyName)
{
    public string DisplayName => $"{FamilyName}  —  {FileName}";
}

public sealed record FontImportResult(int ImportedCount, int SkippedCount);
