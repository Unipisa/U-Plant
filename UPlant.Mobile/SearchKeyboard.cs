namespace UPlant.Mobile;

internal static class SearchKeyboard
{
    public static async Task DismissAsync(Entry entry)
    {
        await entry.HideSoftInputAsync(CancellationToken.None);
        entry.Unfocus();
    }
}
