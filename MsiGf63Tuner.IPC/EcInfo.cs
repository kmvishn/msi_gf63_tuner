using MessagePack;
using System;

namespace MsiGf63Tuner.IPC;

[MessagePackObject]
public class EcInfo
{
    [Key(0)]
    public string Version { get; set; }

    [Key(1)]
    public DateTime Date { get; set; }
}
