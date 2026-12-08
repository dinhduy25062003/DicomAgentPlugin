using DicomAgent.Application.Models;
using DicomAgent.Infrastructure.Capture;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.IO.Buffer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DicomAgent.IntegrationTests;

public sealed class DicomUploadCompressionTests
{
    [Fact]
    public async Task UploadNamesUseOriginalBaseAndStableImageIdsForSameNamedFiles()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{TestFixture.FreePort()}");
        await using var saas = builder.Build();
        var receivedNames = new List<string[]>();
        saas.MapPost("/api/IrAttachments", async context =>
        {
            var form = await context.Request.ReadFormAsync();
            receivedNames.Add(form.Files.Select(file => file.FileName).ToArray());
            context.Response.StatusCode = 200;
        });
        await saas.StartAsync();
        await using var fixture = new TestFixture();
        var files = new List<CaptureFile>();
        for (var index = 0; index < 2; index++)
        {
            var path = Path.Combine(fixture.Data, $"image-{index}.dcm");
            await Image(8, 8, false, 1, 1, false).SaveAsync(path);
            files.Add(new CaptureFile(Guid.NewGuid(), "Ảnh chụp.01.DICOM", path, new FileInfo(path).Length,
                null, null, "", "", DateTime.UtcNow));
        }
        var request = new CaptureRequest(Guid.NewGuid(), "demo",
            new CaptureInput("model", Guid.NewGuid(), "entity", "model", "service", "123", "patient"),
            DateTime.UtcNow, "uploading", files.ToArray());
        var client = new SaasAttachmentClient(fixture.Options, NullLogger<SaasAttachmentClient>.Instance);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var result = await client.UploadAsync(request, saas.Urls.Single(), "Bearer synthetic", default);
            Assert.Equal(200, result.StatusCode);
            Assert.True(result.RequestSent);
        }
        Assert.Equal(2, receivedNames.Count);
        var expected = files.Select(file => $"Ảnh chụp.01_{file.Id:D}.dcm").ToArray();
        Assert.Equal(expected, receivedNames[0]);
        Assert.Equal(expected, receivedNames[1]);
        Assert.NotEqual(receivedNames[0][0], receivedNames[0][1]);
        Assert.All(files, file => Assert.Equal("Ảnh chụp.01.DICOM", file.FileName));
        await saas.StopAsync();
    }

    [Theory]
    [InlineData(8, 8, false, 1, 1, false)]
    [InlineData(16, 16, false, 1, 1, false)]
    [InlineData(16, 16, true, 2, 1, false)]
    [InlineData(8, 8, false, 2, 3, false)]
    [InlineData(16, 16, false, 1, 3, false)]
    [InlineData(16, 12, false, 2, 1, true)]
    public async Task Jpeg2000RoundTripPreservesEveryFrameAndMetadata(int bits, int stored, bool signed,
        int frames, int samples, bool implicitVr)
    {
        await using var fixture = new TestFixture();
        var file = Image(bits, stored, signed, frames, samples, implicitVr);
        var path = Path.Combine(fixture.Data, "original.dcm");
        await file.SaveAsync(path);
        var original = await File.ReadAllBytesAsync(path);
        string temporaryPath;
        await using (var stream = await DicomUploadCompressor.OpenAsync(path, default))
        {
            temporaryPath = Assert.IsType<FileStream>(stream).Name;
            var compressed = await DicomFile.OpenAsync(stream, FileReadOption.ReadAll);
            Assert.Equal(DicomTransferSyntax.JPEG2000Lossless, compressed.FileMetaInfo.TransferSyntax);
            Assert.Equal(DicomTransferSyntax.JPEG2000Lossless, compressed.Dataset.InternalTransferSyntax);
            Assert.True(stream.Length < original.Length);
            var decoded = new DicomTranscoder(DicomTransferSyntax.JPEG2000Lossless,
                DicomTransferSyntax.ExplicitVRLittleEndian).Transcode(compressed);
            var expected = DicomPixelData.Create(file.Dataset);
            var actual = DicomPixelData.Create(decoded.Dataset);
            Assert.Equal(expected.NumberOfFrames, actual.NumberOfFrames);
            Assert.Equal(expected.PhotometricInterpretation, actual.PhotometricInterpretation);
            Assert.Equal(expected.BitsStored, actual.BitsStored);
            Assert.Equal(expected.PixelRepresentation, actual.PixelRepresentation);
            for (var frame = 0; frame < frames; frame++)
                Assert.Equal(expected.GetFrame(frame).Data, actual.GetFrame(frame).Data);
            foreach (var tag in new[] { DicomTag.SOPClassUID, DicomTag.SOPInstanceUID, DicomTag.StudyInstanceUID,
                DicomTag.SeriesInstanceUID, DicomTag.PatientID, DicomTag.PatientName, DicomTag.Modality })
                Assert.Equal(file.Dataset.GetString(tag), compressed.Dataset.GetString(tag));
            Assert.Equal("PRIVATE-TEST", compressed.Dataset.GetSequence(DicomTag.ReferencedStudySequence)
                .Items[0].GetString(DicomTag.StudyDescription));
        }
        Assert.False(File.Exists(temporaryPath));
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task OtherLosslessSyntaxIsTranscodedWithoutChangingPixels()
    {
        await using var fixture = new TestFixture();
        var file = Image(16, 16, false, 2, 1, false);
        var rle = new DicomTranscoder(file.Dataset.InternalTransferSyntax, DicomTransferSyntax.RLELossless).Transcode(file);
        var path = Path.Combine(fixture.Data, "rle.dcm");
        await rle.SaveAsync(path);
        await using var stream = await DicomUploadCompressor.OpenAsync(path, default);
        var compressed = await DicomFile.OpenAsync(stream, FileReadOption.ReadAll);
        Assert.Equal(DicomTransferSyntax.JPEG2000Lossless, compressed.Dataset.InternalTransferSyntax);
        var decoded = new DicomTranscoder(DicomTransferSyntax.JPEG2000Lossless,
            DicomTransferSyntax.ExplicitVRLittleEndian).Transcode(compressed);
        for (var frame = 0; frame < 2; frame++)
            Assert.Equal(DicomPixelData.Create(file.Dataset).GetFrame(frame).Data,
                DicomPixelData.Create(decoded.Dataset).GetFrame(frame).Data);
    }

    [Fact]
    public async Task Signed12BitCodecMismatchFallsBackToTheUnchangedOriginal()
    {
        await using var fixture = new TestFixture();
        var path = Path.Combine(fixture.Data, "signed12.dcm");
        await Image(16, 12, true, 3, 1, false).SaveAsync(path);
        var original = await File.ReadAllBytesAsync(path);
        await using var stream = await DicomUploadCompressor.OpenAsync(path, default);
        using var uploaded = new MemoryStream();
        await stream.CopyToAsync(uploaded);
        Assert.Equal(original, uploaded.ToArray());
    }

    [Fact]
    public async Task TinyImageIsSentUnchanged()
    {
        await using var fixture = new TestFixture();
        var path = Path.Combine(fixture.Data, "tiny.dcm");
        await TestFixture.File().SaveAsync(path);
        var original = await File.ReadAllBytesAsync(path);
        await using var stream = await DicomUploadCompressor.OpenAsync(path, default);
        using var uploaded = new MemoryStream();
        await stream.CopyToAsync(uploaded);
        Assert.Equal(original, uploaded.ToArray());
    }

    [Fact]
    public async Task IncompressibleImageDoesNotIncreaseUploadSizeOrLeaveTemporaryFiles()
    {
        await using var fixture = new TestFixture();
        var path = Path.Combine(fixture.Data, "noise.dcm");
        var file = Image(8, 8, false, 1, 1, false);
        var noise = new byte[256 * 512];
        new Random(42).NextBytes(noise);
        file.Dataset.AddOrUpdate(new DicomOtherByte(DicomTag.PixelData, noise));
        await file.SaveAsync(path);
        var original = await File.ReadAllBytesAsync(path);
        var before = Directory.GetFiles(Path.GetTempPath(), "dicom-upload-*");
        await using var stream = await DicomUploadCompressor.OpenAsync(path, default);
        using var uploaded = new MemoryStream();
        await stream.CopyToAsync(uploaded);
        Assert.Equal(original, uploaded.ToArray());
        Assert.Equal(before, Directory.GetFiles(Path.GetTempPath(), "dicom-upload-*"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AlreadyJpeg2000LosslessAndNonImageDicomAreSentUnchanged(bool compressed)
    {
        await using var fixture = new TestFixture();
        var file = Image(8, 8, false, 1, 1, false);
        var path = Path.Combine(fixture.Data, "original.dcm");
        if (compressed)
        {
            var raw = Path.Combine(fixture.Data, "raw.dcm");
            await file.SaveAsync(raw);
            await using var prepared = await DicomUploadCompressor.OpenAsync(raw, default);
            await using var target = File.Create(path);
            await prepared.CopyToAsync(target);
        }
        else
        {
            file.Dataset.Remove(DicomTag.PixelData);
            await file.SaveAsync(path);
        }
        var original = await File.ReadAllBytesAsync(path);
        await using var stream = await DicomUploadCompressor.OpenAsync(path, default);
        using var uploaded = new MemoryStream();
        await stream.CopyToAsync(uploaded);
        Assert.Equal(original, uploaded.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreparationFailureOrCancellationSendsNoHttpAndKeepsOriginals(bool cancelled)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{TestFixture.FreePort()}");
        await using var saas = builder.Build();
        var count = 0;
        saas.MapPost("/api/IrAttachments", () => Interlocked.Increment(ref count));
        await saas.StartAsync();
        await using var fixture = new TestFixture();
        var good = Path.Combine(fixture.Data, "good.dcm");
        await Image(8, 8, false, 1, 1, false).SaveAsync(good);
        var bad = Path.Combine(fixture.Data, "invalid.dcm");
        await File.WriteAllTextAsync(bad, "not a DICOM file");
        var before = Directory.GetFiles(Path.GetTempPath(), "dicom-upload-*");
        var originals = new[] { await File.ReadAllBytesAsync(good), await File.ReadAllBytesAsync(bad) };
        var request = new CaptureRequest(Guid.NewGuid(), "demo",
            new CaptureInput("model", Guid.NewGuid(), "entity", "model", "service", "123", "patient"),
            DateTime.UtcNow, "uploading", new[] { good, bad }.Select(path => new CaptureFile(Guid.NewGuid(),
                Path.GetFileName(path), path, new FileInfo(path).Length, null, null, "", "", DateTime.UtcNow)).ToArray());
        using var cancellation = new CancellationTokenSource();
        if (cancelled)
            cancellation.Cancel();
        var client = new SaasAttachmentClient(fixture.Options, NullLogger<SaasAttachmentClient>.Instance);
        var result = await client.UploadAsync(request, saas.Urls.Single(), "Bearer synthetic", cancellation.Token);
        Assert.False(result.RequestSent);
        Assert.Null(result.StatusCode);
        Assert.Equal(0, count);
        Assert.Equal(before, Directory.GetFiles(Path.GetTempPath(), "dicom-upload-*"));
        Assert.Equal(originals[0], await File.ReadAllBytesAsync(good));
        Assert.Equal(originals[1], await File.ReadAllBytesAsync(bad));
        await saas.StopAsync();
    }

    private static DicomFile Image(int bits, int stored, bool signed, int frames, int samples, bool implicitVr)
    {
        var file = TestFixture.File(syntax: implicitVr ? DicomTransferSyntax.ImplicitVRLittleEndian : null);
        var dataset = file.Dataset;
        dataset.AddOrUpdate(DicomTag.Rows, (ushort)256);
        dataset.AddOrUpdate(DicomTag.Columns, (ushort)512);
        dataset.AddOrUpdate(DicomTag.BitsAllocated, (ushort)bits);
        dataset.AddOrUpdate(DicomTag.BitsStored, (ushort)stored);
        dataset.AddOrUpdate(DicomTag.HighBit, (ushort)(stored - 1));
        dataset.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)(signed ? 1 : 0));
        dataset.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)samples);
        dataset.AddOrUpdate(DicomTag.PhotometricInterpretation, samples == 3 ? "RGB" : "MONOCHROME2");
        if (samples == 3)
            dataset.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
        dataset.AddOrUpdate(new DicomSequence(DicomTag.ReferencedStudySequence,
            new DicomDataset { { DicomTag.StudyDescription, "PRIVATE-TEST" } }));
        var pixels = DicomPixelData.Create(dataset, true);
        for (var frame = 0; frame < frames; frame++)
        {
            var bytes = new byte[256 * 512 * samples * bits / 8];
            for (var sample = 0; sample < 256 * 512 * samples; sample++)
            {
                var value = (sample / (512 * samples) + frame * 11) % 256;
                if (signed)
                    value -= 128;
                if (bits == 8)
                    bytes[sample] = (byte)value;
                else
                    System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(sample * 2), (short)value);
            }
            pixels.AddFrame(new MemoryByteBuffer(bytes));
        }
        return file;
    }
}
