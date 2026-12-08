using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using DicomJpeg2000Params = FellowOakDicom.Imaging.NativeCodec.DicomJpeg2000Params;

namespace DicomAgent.Infrastructure.Capture;

public static class DicomUploadCompressor
{
    public static async Task<Stream> OpenAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = File.OpenRead(path);
        var keepSource = false;
        try
        {
            var file = await DicomFile.OpenAsync(source, FileReadOption.ReadLargeOnDemand);
            ct.ThrowIfCancellationRequested();
            // The native encoder uses six resolutions, requiring both dimensions to be at least 32.
            if (file.Dataset.InternalTransferSyntax == DicomTransferSyntax.JPEG2000Lossless ||
                !file.Dataset.Contains(DicomTag.PixelData) ||
                file.Dataset.GetSingleValue<ushort>(DicomTag.Rows) < 32 ||
                file.Dataset.GetSingleValue<ushort>(DicomTag.Columns) < 32)
            {
                source.Position = 0;
                keepSource = true;
                return source;
            }

            var transcoder = new DicomTranscoder(file.Dataset.InternalTransferSyntax,
                DicomTransferSyntax.JPEG2000Lossless, outputCodecParams: new DicomJpeg2000Params
                {
                    Irreversible = false,
                    Rate = 0,
                    RateLevels = [],
                    AllowMCT = false
                });
            var compressed = transcoder.Transcode(file);
            ct.ThrowIfCancellationRequested();
            if (!PixelsMatch(file, compressed, ct))
            {
                source.Position = 0;
                keepSource = true;
                return source;
            }
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            // Stage every attachment before sending HTTP; never overwrite the stored original.
            var output = new FileStream(Path.Combine(Path.GetTempPath(), "dicom-upload-" + Guid.NewGuid().ToString("N")), options);
            try
            {
                await compressed.SaveAsync(output);
                ct.ThrowIfCancellationRequested();
                if (output.Length >= source.Length)
                {
                    await output.DisposeAsync();
                    source.Position = 0;
                    keepSource = true;
                    return source;
                }
                output.Position = 0;
                return output;
            }
            catch
            {
                await output.DisposeAsync();
                throw;
            }
        }
        finally
        {
            if (!keepSource)
                await source.DisposeAsync();
        }
    }

    private static bool PixelsMatch(DicomFile original, DicomFile compressed, CancellationToken ct)
    {
        var expected = DicomPixelData.Create(original.Dataset);
        var actual = DicomPixelData.Create(compressed.Dataset);
        if (expected.NumberOfFrames != actual.NumberOfFrames || expected.Width != actual.Width ||
            expected.Height != actual.Height || expected.BitsStored != actual.BitsStored ||
            expected.PixelRepresentation != actual.PixelRepresentation ||
            expected.SamplesPerPixel != actual.SamplesPerPixel ||
            expected.PhotometricInterpretation != actual.PhotometricInterpretation ||
            expected.PlanarConfiguration != actual.PlanarConfiguration)
            return false;

        var decodeOriginal = new DicomTranscoder(original.Dataset.InternalTransferSyntax, DicomTransferSyntax.ExplicitVRLittleEndian);
        var decodeCompressed = new DicomTranscoder(DicomTransferSyntax.JPEG2000Lossless, DicomTransferSyntax.ExplicitVRLittleEndian);
        for (var frame = 0; frame < expected.NumberOfFrames; frame++)
        {
            ct.ThrowIfCancellationRequested();
            var before = decodeOriginal.DecodeFrame(original.Dataset, frame).Data;
            var after = decodeCompressed.DecodeFrame(compressed.Dataset, frame).Data;
            // Some native codec paths alter signed pixels; never upload those conversions.
            if (!before.AsSpan().SequenceEqual(after))
                return false;
        }
        return true;
    }
}
