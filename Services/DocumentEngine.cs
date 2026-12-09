using TXTextControl;

namespace TXTextControl.Blazor.ContractReview.Services;

public static class DocumentEngine
{
    public static byte[] Convert(byte[] input, BinaryStreamType format)
    {
        using var tx = new ServerTextControl();
        tx.Create();
        tx.Load(input, BinaryStreamType.WordprocessingML);
        tx.Save(out byte[] result, format);
        return result;
    }
}
