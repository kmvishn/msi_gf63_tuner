using MessagePack;

namespace MsiGf63Tuner.IPC;

internal static class Constants
{
    public static readonly MessagePackSerializerOptions SerializerOptions =
        MessagePackSerializerOptions.Standard.WithSecurity(MessagePackSecurity.TrustedData);
}
