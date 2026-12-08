using System.Diagnostics;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Net.Http.Json;
using DicomAgent.Application.Models;
using DicomAgent.Application.Services;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DicomAgent.IntegrationTests;

public sealed class HostProcessTests
{
    [Fact]
    public async Task HostCompressesImportedDicomBeforeUploadingToSaas()
    {
        if (OperatingSystem.IsWindows()) return;
        await using var fixture = new TestFixture();
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{TestFixture.FreePort()}");
        await using var saas = builder.Build();
        var received = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        string? uploadedFileName = null;
        saas.MapPost("/api/IrAttachments", async context =>
        {
            var form = await context.Request.ReadFormAsync();
            using var bytes = new MemoryStream();
            var attachment = Assert.Single(form.Files);
            uploadedFileName = attachment.FileName;
            await attachment.CopyToAsync(bytes);
            received.TrySetResult(bytes.ToArray());
            context.Response.StatusCode = 200;
        });
        await saas.StartAsync();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DicomAgent.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var configuration = AppContext.BaseDirectory.Contains("Release") ? "Release" : "Debug";
        var hostPath = Environment.GetEnvironmentVariable("DICOM_AGENT_TEST_HOST") ??
            Path.Combine(root.FullName, "src", "DicomAgent.Host", "bin", configuration, "net8.0", "DicomAgent.Host.dll");
        var local = new LocalApiOptions { Port = TestFixture.FreePort(), SaasBaseUrlTemplate = saas.Urls.Single() };
        await File.WriteAllTextAsync(Path.Combine(fixture.Data, "settings.json"),
            JsonSerializer.Serialize(new AgentSettings(fixture.Options, new()) { LocalApi = local }));
        var original = TestFixture.File();
        original.Dataset.AddOrUpdate(DicomTag.Rows, (ushort)256);
        original.Dataset.AddOrUpdate(DicomTag.Columns, (ushort)512);
        var pixels = Enumerable.Range(0, 256 * 512).Select(x => (byte)(x / 512)).ToArray();
        original.Dataset.AddOrUpdate(new DicomOtherByte(DicomTag.PixelData, pixels));
        var path = Path.Combine(fixture.Data, "source.dcm");
        await original.SaveAsync(path);
        var originalBytes = await File.ReadAllBytesAsync(path);
        using var process = Start(hostPath, fixture.Data);
        try
        {
            await WaitForHostAsync(process);
            using var web = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{local.Port}") };
            web.DefaultRequestHeaders.Add("Authorization", "Bearer synthetic");
            web.DefaultRequestHeaders.Add("TenantName", "demo");
            using var response = await web.PostAsJsonAsync("api/capture-requests",
                new CaptureInput("model", Guid.NewGuid(), "entity", "model", "service", "123", "patient"));
            response.EnsureSuccessStatusCode();
            var request = (await response.Content.ReadFromJsonAsync<CaptureRequest>())!;
            var management = new ManagementClient();
            Assert.True((await management.ImportAsync(request.Id, path)).Success);
            var attached = Assert.Single((await management.SendAsync(new("captures"))).Captures!.Requests);
            Assert.Equal("source.dcm", Assert.Single(attached.Files).FileName);
            Assert.True((await management.SendAsync(new("capture-done", RequestId: request.Id,
                FileIds: attached.Files.Select(x => x.Id).ToArray()))).Success);
            var uploaded = await received.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal($"source_{attached.Files[0].Id:D}.dcm", uploadedFileName);
            Assert.True(uploaded.Length < originalBytes.Length);
            using var stream = new MemoryStream(uploaded);
            var compressed = await DicomFile.OpenAsync(stream, FileReadOption.ReadAll);
            Assert.Equal(DicomTransferSyntax.JPEG2000Lossless, compressed.Dataset.InternalTransferSyntax);
            var decoded = new DicomTranscoder(DicomTransferSyntax.JPEG2000Lossless,
                DicomTransferSyntax.ExplicitVRLittleEndian).Transcode(compressed);
            Assert.Equal(pixels, DicomPixelData.Create(decoded.Dataset).GetFrame(0).Data);
            var stored = await DicomFile.OpenAsync(Assert.Single(attached.Files).FilePath);
            Assert.Equal(DicomTransferSyntax.ExplicitVRLittleEndian, stored.Dataset.InternalTransferSyntax);
            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path));
        }
        finally
        {
            if (!process.HasExited)
                await StopAsync(process);
            await saas.StopAsync();
        }
    }

    [Fact]
    public async Task HostRestartsWithPersistentSettingsAndSurvivesManagementClientClosure()
    {
        if (OperatingSystem.IsWindows()) return; // Linux signal/process smoke test; Windows service lifecycle needs Windows validation.
        await using var fixture = new TestFixture();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DicomAgent.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var configuration = AppContext.BaseDirectory.Contains("Release") ? "Release" : "Debug";
        var hostPath = Path.Combine(root.FullName, "src", "DicomAgent.Host", "bin", configuration, "net8.0", "DicomAgent.Host.dll");
        var settingsPath = Path.Combine(fixture.Data, "settings.json");
        await File.WriteAllTextAsync(settingsPath, JsonSerializer.Serialize(new AgentSettings(fixture.Options, new()) { LocalApi = new() { Port = TestFixture.FreePort() } }));
        var client = new ManagementClient();
        var process = Start(hostPath, fixture.Data);
        try
        {
            await WaitForHostAsync(process);
            Assert.Equal("Running", (await client.SendAsync(new("status"))).Status!.State);
            Assert.Equal(FellowOakDicom.Network.DicomStatus.Success, await fixture.SendAsync(TestFixture.File()));
            // Each request opens and closes its own management connection. Reception remains independent.
            Assert.Equal(FellowOakDicom.Network.DicomStatus.Success, await fixture.SendAsync());
            var settings = (await client.SendAsync(new("settings"))).Settings!;
            settings.Dicom.AeTitle = "AFTER_RESTART";
            Assert.True((await client.SendAsync(new("save", settings))).Success);
            Assert.True((await client.SendAsync(new("status"))).Status!.RestartRequired);
            await StopAsync(process);
            Assert.False(File.Exists(Path.Combine(fixture.Data, "management.sock")));
            process.Dispose(); process = Start(hostPath, fixture.Data);
            await WaitForHostAsync(process);
            var restarted = (await client.SendAsync(new("status"))).Status!;
            Assert.Equal("AFTER_RESTART", restarted.ActiveConfiguration.AeTitle);
            Assert.False(restarted.RestartRequired);
            Assert.Equal(1, restarted.TotalReceivedFiles);
            Assert.Equal(FellowOakDicom.Network.DicomStatus.Success, await fixture.SendAsync(called: "AFTER_RESTART"));
        }
        finally { if (!process.HasExited) await StopAsync(process); process.Dispose(); }
    }
    private static Process Start(string path, string data)
    {
        var isAssembly = path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        var info = new ProcessStartInfo(isAssembly ? "dotnet" : path) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (isAssembly)
            info.ArgumentList.Add(path);
        info.Environment["DICOM_AGENT_DATA"] = data;
        info.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = Path.Combine(data, ".bundle");
        var process = Process.Start(info)!;
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        return process;
    }
    private static async Task WaitForHostAsync(Process process)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            Assert.False(process.HasExited, "Host exited before opening its local HTTP API.");
            try
            {
                if ((await new ManagementClient().SendAsync(new("status"), timeout.Token)).Status?.State == "Running") return;
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or InvalidDataException) { }
            await Task.Delay(50, timeout.Token);
        }
    }
    private static async Task StopAsync(Process process)
    {
        Assert.Equal(0, kill(process.Id, 15));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await process.WaitForExitAsync(timeout.Token);
        Assert.Equal(0, process.ExitCode);
    }
    [DllImport("libc", SetLastError = true)] private static extern int kill(int pid, int signal);
}
