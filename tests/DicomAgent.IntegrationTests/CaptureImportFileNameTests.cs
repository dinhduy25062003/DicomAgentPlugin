using System.Net.Http.Json;
using DicomAgent.Application.Abstractions;
using DicomAgent.Application.Models;
using DicomAgent.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DicomAgent.IntegrationTests;

public sealed class CaptureImportFileNameTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("Ảnh chụp.01.DICOM", "Ảnh chụp.01.DICOM")]
    [InlineData("C:\\fakepath\\CT_small.dcm", "CT_small.dcm")]
    [InlineData("/tmp/samples/CT_small.dcm", "CT_small.dcm")]
    public async Task ImportPreservesOptionalOriginalNameAndRetainsUidStorageAfterReload(string? name, string? expected)
    {
        await using var fixture = new TestFixture();
        await fixture.Repository.InitializeAsync(default);
        var captures = fixture.Provider.GetRequiredService<ICaptureRequestService>();
        var id = Guid.NewGuid();
        await captures.ReceiveAsync(id, "demo", "Bearer synthetic",
            new CaptureInput("model", Guid.NewGuid(), "entity", "model", "service", "123", "patient"), default);
        using var api = fixture.Api();
        await api.StartAsync(default);
        try
        {
            var path = Path.Combine(fixture.Data, "source.dcm");
            await TestFixture.File().SaveAsync(path);
            var sourceBytes = await File.ReadAllBytesAsync(path);
            var connection = await ManagementClient.ConnectionAsync();
            using var client = new HttpClient();
            using var message = new HttpRequestMessage(HttpMethod.Post,
                new Uri(new Uri(connection.BaseUrl), $"api/management/captures/{id}/files"));
            message.Headers.Add("X-DicomAgent-Key", connection.Key);
            message.Content = new ByteArrayContent(sourceBytes);
            message.Content.Headers.ContentType = new("application/dicom");
            if (name is not null)
                message.Content.Headers.ContentDisposition = new("attachment") { FileNameStar = name };
            using var response = await client.SendAsync(message);
            response.EnsureSuccessStatusCode();
            var result = (await response.Content.ReadFromJsonAsync<ManagementResponse>())!;
            Assert.True(result.Success, result.Error);
            var imported = Assert.Single(Assert.Single((await captures.SnapshotAsync(default)).Requests).Files);
            Assert.Equal(expected ?? imported.SopInstanceUid + ".dcm", imported.FileName);
            Assert.Equal(imported.SopInstanceUid + ".dcm", Path.GetFileName(imported.FilePath));
            Assert.Equal(imported.FileSize, new FileInfo(imported.FilePath).Length);
            Assert.Equal(sourceBytes, await File.ReadAllBytesAsync(path));
            var restored = Assert.Single(Assert.Single((await fixture.NewCaptureService().SnapshotAsync(default)).Requests).Files);
            Assert.Equal(imported.Id, restored.Id);
            Assert.Equal(imported.FileName, restored.FileName);
            Assert.Equal(imported.FilePath, restored.FilePath);
        }
        finally
        {
            await api.StopAsync(default);
        }
    }
}
