using Microsoft.JSInterop;

namespace MyCardBase.Mobile;

public sealed class ApiKeyStore(IJSRuntime jsRuntime)
{
    private const string StorageKey = "mycardbase.apiKey";

    public ValueTask<string?> GetAsync() =>
        jsRuntime.InvokeAsync<string?>("localStorage.getItem", StorageKey);

    public ValueTask SaveAsync(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("API Key 不能为空。", nameof(apiKey));
        }

        return jsRuntime.InvokeVoidAsync("localStorage.setItem", StorageKey, apiKey);
    }

    public ValueTask ClearAsync() =>
        jsRuntime.InvokeVoidAsync("localStorage.removeItem", StorageKey);
}
