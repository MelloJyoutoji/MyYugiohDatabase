using SkiaSharp;

namespace MyCardBase.WinForms;

internal sealed class CardImageCache : IDisposable
{
    private static readonly HttpClient HttpClient = new();
    private readonly string _imageDirectory;

    public CardImageCache(string imageDirectory)
    {
        _imageDirectory = imageDirectory;
        Directory.CreateDirectory(_imageDirectory);
    }

    public string ImageDirectory => _imageDirectory;

    public async Task<Image?> GetImageAsync(int illustrationNumber, CancellationToken cancellationToken = default)
    {
        var imagePath = Path.Combine(_imageDirectory, $"{illustrationNumber}.webp");
        if (!File.Exists(imagePath))
        {
            await DownloadImageAsync(illustrationNumber, imagePath, cancellationToken);
        }

        if (!File.Exists(imagePath))
        {
            return null;
        }

        return LoadWebpImage(imagePath);
    }

    private static async Task DownloadImageAsync(int illustrationNumber, string imagePath, CancellationToken cancellationToken)
    {
        var url = $"https://cdn.233.momobako.com/ygoimg/jp/{illustrationNumber}.webp!half";

        try
        {
            using var response = await HttpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            await using var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var fileStream = File.Create(imagePath);
            await sourceStream.CopyToAsync(fileStream, cancellationToken);
        }
        catch
        {
            if (File.Exists(imagePath))
            {
                File.Delete(imagePath);
            }
        }
    }

    private static Image? LoadWebpImage(string imagePath)
    {
        using var managedStream = File.OpenRead(imagePath);
        using var skStream = new SKManagedStream(managedStream);
        using var codec = SKCodec.Create(skStream);
        if (codec is null)
        {
            return null;
        }

        var info = codec.Info.WithColorType(SKColorType.Bgra8888).WithAlphaType(SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(bitmap.Info, bitmap.GetPixels());
        if (result is not SKCodecResult.Success and not SKCodecResult.IncompleteInput)
        {
            return null;
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var memoryStream = new MemoryStream(data.ToArray());
        using var tempImage = Image.FromStream(memoryStream);
        return new Bitmap(tempImage);
    }

    public void Dispose()
    {
    }
}
