using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using UPlant.Controllers;
using UPlant.Models.DB;

namespace UPlant.Services;

internal static class IndividualAttachmentStorage
{
    public static async Task SaveDocumentAsync(
        Entities db, string folder, string name, IFormFile file, CancellationToken token)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        try
        {
            await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                await file.CopyToAsync(stream, token);
            }
            await db.SaveChangesAsync(token);
        }
        catch
        {
            System.IO.File.Delete(path);
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    public static async Task<bool> TrySaveImageAsync(
        Entities db, string root, ImmaginiIndividuo record, IFormFile file, CancellationToken token)
    {
        await using var stream = file.OpenReadStream();
        Image decoded;
        try
        {
            decoded = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
        }
        catch (ArgumentException)
        {
            return false;
        }

        using (decoded)
        {
            if ((long)decoded.Width * decoded.Height > 40_000_000)
            {
                return false;
            }
            const int orientationProperty = 0x112;
            if (decoded.PropertyIdList.Contains(orientationProperty)
                && decoded.GetPropertyItem(orientationProperty)?.Value is { Length: >= 2 } orientation)
            {
                decoded.RotateFlip(BitConverter.ToUInt16(orientation) switch
                {
                    2 => RotateFlipType.RotateNoneFlipX,
                    3 => RotateFlipType.Rotate180FlipNone,
                    4 => RotateFlipType.Rotate180FlipX,
                    5 => RotateFlipType.Rotate90FlipX,
                    6 => RotateFlipType.Rotate90FlipNone,
                    7 => RotateFlipType.Rotate270FlipX,
                    8 => RotateFlipType.Rotate270FlipNone,
                    _ => RotateFlipType.RotateNoneFlipNone
                });
            }
            var path = StaticUtils.SetImgPath(record.individuo.ToString(), record.nomefile, root);
            var thumbnail = StaticUtils.SetThumbImgPath(record.individuo.ToString(), record.nomefile, root);
            try
            {
                token.ThrowIfCancellationRequested();
                decoded.Save(path, ImageFormat.Jpeg);
                using var thumb = new Bitmap(400, 400);
                using (var graphics = Graphics.FromImage(thumb))
                {
                    var side = Math.Min(decoded.Width, decoded.Height);
                    graphics.Clear(Color.White);
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(decoded, new Rectangle(0, 0, thumb.Width, thumb.Height),
                        (decoded.Width - side) / 2, (decoded.Height - side) / 2, side, side, GraphicsUnit.Pixel);
                }
                thumb.Save(thumbnail, ImageFormat.Jpeg);
                db.ImmaginiIndividuo.Add(record);
                await db.SaveChangesAsync(token);
                return true;
            }
            catch
            {
                System.IO.File.Delete(path);
                System.IO.File.Delete(thumbnail);
                throw;
            }
        }
    }
}
