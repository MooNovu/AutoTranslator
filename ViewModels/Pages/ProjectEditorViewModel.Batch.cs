using AutoTranslator.Services.Exception;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.ViewModels.Pages;

public partial class ProjectEditorViewModel
{
    private async Task RunBatchTranslationAsync(
        TranslationPipelineContext[] contexts, CancellationToken cancellationToken)
    {
        var remaining = contexts.ToList();
        var completed = 0;
        var skipped = 0;
        var finished = false;
        var review = contexts[0].ReviewOcrOrder;
        var stageCount = review ? 3 : 2;

        try
        {
            if (!await RunStageAsync("Translation_Batch_Ocr", 0, async (context, _) =>
                {
                    await PrepareOcrAsync(context, cancellationToken);
                    return review
                        ? OcrOrderDialog.ReviewResult.Continue
                        : await ReviewOcrAsync(context, null, cancellationToken);
                }))
                return;

            if (review && !await RunStageAsync("Translation_Batch_Review", 1,
                    (context, status) => ReviewOcrAsync(context, status, cancellationToken)))
                return;

            finished = await RunStageAsync("Translation_Batch_Render", stageCount - 1, async (context, _) =>
            {
                await TranslateAndRenderAsync(context, cancellationToken);
                completed++;
                return OcrOrderDialog.ReviewResult.Continue;
            });
        }
        finally
        {
            BatchSummary = string.Format(_localizationService[finished
                    ? "Translation_Batch_Completed"
                    : "Translation_Batch_Stopped"],
                completed, skipped, contexts.Length - completed - skipped);
        }

        async Task<bool> RunStageAsync(
            string stageKey,
            int stageIndex,
            Func<TranslationPipelineContext, string, Task<OcrOrderDialog.ReviewResult>> execute)
        {
            var stagePages = remaining;
            remaining = [];
            for (var index = 0; index < stagePages.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var context = stagePages[index];
                var status = string.Format(_localizationService["Translation_Batch_Progress"],
                    _localizationService[stageKey], context.Page.Position, index + 1, stagePages.Count);
                TranslationProgress = 100.0 * (stageIndex + (double)index / stagePages.Count) / stageCount;

                while (true)
                {
                    TranslationStatus = status;
                    OcrOrderDialog.ReviewResult result;
                    try
                    {
                        result = await execute(context, status);
                    }
                    catch (Exception ex)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var action = await ShowBatchErrorAsync(status, ex, cancellationToken);
                        if (action == ErrorDialog.BatchAction.Retry)
                            continue;

                        result = action == ErrorDialog.BatchAction.Skip
                            ? OcrOrderDialog.ReviewResult.Skip
                            : OcrOrderDialog.ReviewResult.Stop;
                    }

                    if (result == OcrOrderDialog.ReviewResult.Stop)
                        return false;

                    if (result == OcrOrderDialog.ReviewResult.Skip)
                        skipped++;
                    else
                        remaining.Add(context);
                    break;
                }
            }

            TranslationProgress = 100.0 * (stageIndex + 1) / stageCount;
            return true;
        }
    }

    private async Task<ErrorDialog.BatchAction> ShowBatchErrorAsync(
        string title, Exception error, CancellationToken cancellationToken)
    {
        if (GetDialogOwner() is not { } owner)
            return ErrorDialog.BatchAction.Stop;

        var message = error is LlmException && !_settingsService.Settings.ShowLlmErrorDetails
            ? _localizationService["Llm_Translation_Failed"]
            : error.Message;
        var canRetry = error is not ServiceException serviceError || serviceError.CanRetry;
        var dialog = new ErrorDialog
        {
            DataContext = new ErrorDialogViewModel(title, message, canRetry, ServiceProvider) { IsBatchError = true }
        };
        return await ShowCancelableDialogAsync<ErrorDialog.BatchAction>(dialog, owner, cancellationToken);
    }
}
