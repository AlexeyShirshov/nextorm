using System.Runtime.CompilerServices;
using Valkey.Glide;

namespace NextORM.Valkey;

internal static class GlideCommand
{
    private static readonly ConditionalWeakTable<GlideClient, SemaphoreSlim> Gates = new();

    internal static Task<object?> Send(
        GlideClient client, IEnumerable<GlideString> arguments, CancellationToken cancellationToken)
    {
        var gate = Gates.GetValue(client, static _ => new SemaphoreSlim(16, 16));
        cancellationToken.ThrowIfCancellationRequested();
        if (!gate.Wait(0))
            throw new IOException("The Valkey client has reached the provider's in-flight command limit.");
        return SendAndRelease().WaitAsync(cancellationToken);

        async Task<object?> SendAndRelease()
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return await client.CustomCommand(arguments).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
