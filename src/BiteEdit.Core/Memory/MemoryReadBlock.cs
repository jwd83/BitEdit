namespace BiteEdit.Core.Memory;

public readonly record struct MemoryReadBlock(ulong Address, byte[] Bytes);
