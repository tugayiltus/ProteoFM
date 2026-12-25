using QRCoder;

namespace ProteoFM.Modules.Platform;

/// <summary>Draws an address as a QR code. A quarter of the picture can be damaged and it is still read.</summary>
internal static class QrDrawing
{
    private const int ModuleSize = 8;

    public static string ToSvg(string address)
    {
        using var data = QRCodeGenerator.GenerateQrCode(address, QRCodeGenerator.ECCLevel.Q);
        using var image = new SvgQRCode(data);
        return image.GetGraphic(
            ModuleSize, "#000000", "#ffffff", drawQuietZones: true, SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}
