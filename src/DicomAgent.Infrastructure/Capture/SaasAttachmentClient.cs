using System.Net.Http.Headers;
using DicomAgent.Application.Abstractions;
using DicomAgent.Application.Models;
using Microsoft.Extensions.Logging;

namespace DicomAgent.Infrastructure.Capture;

public sealed class SaasAttachmentClient(DicomOptions dicom, ILogger<SaasAttachmentClient> logger) : ISaasAttachmentClient
{
    public async Task<AttachmentUploadResult> UploadAsync(CaptureRequest request, string serverUrl, string authorization, CancellationToken ct)
    {
        var sent = false;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(serverUrl), "api/IrAttachments"));
            message.Headers.Authorization = AuthenticationHeaderValue.Parse(authorization);
            using var form = new MultipartFormDataContent(); message.Content = form;
            form.Add(new StringContent(request.Info.ResId.ToString()), "ResId");
            form.Add(new StringContent(request.Info.ResModel), "ResModel");
            form.Add(new StringContent(request.TenantName), "Attachments.Tenant");
            foreach (var file in request.Files)
            {
                var info = new FileInfo(file.FilePath);
                if (!info.Exists || info.Length != file.FileSize || info.Length > dicom.MaxInstanceBytes)
                    throw new IOException("A selected file is missing or changed.");
                var content = new StreamContent(await DicomUploadCompressor.OpenAsync(file.FilePath, ct));
                content.Headers.ContentType = new("application/dicom");
                var baseName = Path.GetFileNameWithoutExtension(file.FileName.Replace('\\', '/'));
                if (string.IsNullOrWhiteSpace(baseName))
                    baseName = "DICOM";
                // The persisted image ID keeps the name stable across restarts and confirmed retries.
                form.Add(content, "Attachments.Files", $"{baseName}_{file.Id:D}.dcm");
                logger.LogInformation("DICOM upload prepared: {OriginalBytes} -> {UploadBytes} bytes.",
                    file.FileSize, content.Headers.ContentLength);
            }
            ct.ThrowIfCancellationRequested();
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            sent = true;
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return new((int)response.StatusCode, sent);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Capture upload did not complete ({ErrorType}).", ex.GetType().Name);
            return new(null, sent);
        }
    }
}
