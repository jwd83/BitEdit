namespace BitEdit.Core.Memory;

public readonly record struct MemoryReadBlock(ulong Address, byte[] Bytes);
