namespace WinCtl.Mcp.Core;

/// <summary>An expected failure whose message is written for the AI client to read and act on.</summary>
public sealed class WinCtlException(string message) : Exception(message);
