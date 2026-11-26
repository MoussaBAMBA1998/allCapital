using AllianceCapital.Application.Documents;
using SkiaSharp;
using PDFtoImage;
// PDFtoImage marks platforms broadly; entry points below explicitly guard Windows/Linux.
#pragma warning disable CA1416

namespace AllianceCapital.Infrastructure.Documents;

/// <summary>Renders to raster pixels only; never launches the original document or executes PDF actions.</summary>
public sealed class SafeDocumentRenderer:IDocumentRenderer
{
    private const long MaxPixels=20_000_000;
    private static RenderOptions PdfOptions(byte[] content,int page)
    {
        var size=Conversion.GetPageSize(content,page);
        if(!float.IsFinite(size.Width)||!float.IsFinite(size.Height)||size.Width<=0||size.Height<=0||size.Width>14400||size.Height>14400)throw new InvalidDataException();
        double scale=Math.Min(1200d/size.Width,1200d/size.Height);
        return new(Width:Math.Max(1,(int)Math.Round(size.Width*scale)),Height:Math.Max(1,(int)Math.Round(size.Height*scale)),WithAnnotations:false,WithFormFill:false,WithAspectRatio:false);
    }
    public void Validate(string fileName,byte[] content)
    {
        if(!OperatingSystem.IsWindows()&&!OperatingSystem.IsLinux())throw new PlatformNotSupportedException();
        try
        {
            var ext=Path.GetExtension(fileName).ToLowerInvariant();
            if(ext==".pdf")
            {
                if(content.Length<8||!content.AsSpan(0,5).SequenceEqual("%PDF-"u8))throw new InvalidDataException();
                int count=Conversion.GetPageCount(content);if(count is <1 or >200)throw new InvalidDataException();
                foreach(var size in Conversion.GetPageSizes(content))if(!float.IsFinite(size.Width)||!float.IsFinite(size.Height)||size.Width<=0||size.Height<=0||size.Width>14400||size.Height>14400)throw new InvalidDataException();
                using var rendered=Conversion.ToImage(content,page:0,options:PdfOptions(content,0));if(rendered is null)throw new InvalidDataException();
            }
            else
            {
                using var stream=new SKMemoryStream(content);using var codec=SKCodec.Create(stream)??throw new InvalidDataException();
                var expected=ext==".png"?SKEncodedImageFormat.Png:SKEncodedImageFormat.Jpeg;
                if(codec.EncodedFormat!=expected || codec.Info.Width<=0 || codec.Info.Height<=0 || (long)codec.Info.Width*codec.Info.Height>MaxPixels)throw new InvalidDataException();
                using var bitmap=new SKBitmap(codec.Info);if(codec.GetPixels(bitmap.Info,bitmap.GetPixels())!=SKCodecResult.Success)throw new InvalidDataException();
            }
        }
        catch(Exception e) when(e is not OutOfMemoryException){throw new InvalidDataException("Fichier invalide, corrompu, protégé ou non pris en charge.",e);}
    }
    public DocumentPreview Render(string fileName,byte[] content,int page)
    {
        if(!OperatingSystem.IsWindows()&&!OperatingSystem.IsLinux())throw new PlatformNotSupportedException();
        Validate(fileName,content);try
        {
            SKBitmap? image;int pages;
            if(Path.GetExtension(fileName).Equals(".pdf",StringComparison.OrdinalIgnoreCase))
            {
                pages=Conversion.GetPageCount(content);if(page>=pages)throw new ArgumentOutOfRangeException(nameof(page));
                image=Conversion.ToImage(content,page:page,options:PdfOptions(content,page));
            }
            else {pages=1;if(page!=0)throw new ArgumentOutOfRangeException(nameof(page));image=SKBitmap.Decode(content);}
            using(image){if(image is null)throw new InvalidDataException("Aperçu impossible.");using var encoded=image.Encode(SKEncodedImageFormat.Png,100);return new(encoded.ToArray(),pages,page);}
        }
        catch(ArgumentOutOfRangeException){throw;}
        catch(Exception e) when(e is not OutOfMemoryException){throw new InvalidDataException("Aperçu impossible.",e);}
    }
}
