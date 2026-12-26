using System.Buffers;
using Microsoft.AspNetCore.Connections;

namespace ProteoFM.Images;

/// <summary>
/// The memory in which the web server receives and sends. The one that comes with it keeps used blocks as they are, so
/// parts of an earlier image would stay in this process. Here each block is new, and it is cleared when it is given back.
/// </summary>
public sealed class ClearedMemory : MemoryPool<byte>, IMemoryPoolFactory<byte>
{
    private const int BlockSize = 4096;

    public override int MaxBufferSize => BlockSize;

    public MemoryPool<byte> Create(MemoryPoolOptions? options = null) => new ClearedMemory();

    public override IMemoryOwner<byte> Rent(int minBufferSize = -1)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minBufferSize, BlockSize);
        return new Block();
    }

    protected override void Dispose(bool disposing)
    {
    }

    // The network writes into it directly, so the garbage collector must not move it and leave a copy.
    private sealed class Block : IMemoryOwner<byte>
    {
        private readonly byte[] content = GC.AllocateUninitializedArray<byte>(BlockSize, pinned: true);

        public Memory<byte> Memory => content;

        public void Dispose() => content.AsSpan().Clear();
    }
}
