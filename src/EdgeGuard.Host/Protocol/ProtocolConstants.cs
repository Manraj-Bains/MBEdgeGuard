namespace EdgeGuard.Host.Protocol;

public static class ProtocolConstants
{
    public const string PipeName = "MBEdgeGuard.Live.v1";
    public const int SchemaVersion = 1;
    public const int MaxMessageBytes = 65_536;
    public const int DefaultStaleThresholdMs = 2000;
    public const string ApplicationVersion = "0.1.0";
}
