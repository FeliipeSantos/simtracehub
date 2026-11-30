using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace SimTraceHub.Agent.Core.Memory;

/// <summary>
/// Read-only view over a block of memory (a game's shared memory, or a byte array in tests).
/// All values are little-endian, as written by the games on x86/x64 Windows.
/// </summary>
public interface IMemoryRegion : IDisposable
{
    long Length { get; }
    void Read(long offset, Span<byte> destination);
}

public static class MemoryRegionExtensions
{
    public static int ReadInt32(this IMemoryRegion r, long offset)
    {
        Span<byte> b = stackalloc byte[4];
        r.Read(offset, b);
        return BinaryPrimitives.ReadInt32LittleEndian(b);
    }

    public static uint ReadUInt32(this IMemoryRegion r, long offset) => unchecked((uint)r.ReadInt32(offset));

    public static float ReadSingle(this IMemoryRegion r, long offset)
    {
        Span<byte> b = stackalloc byte[4];
        r.Read(offset, b);
        return BinaryPrimitives.ReadSingleLittleEndian(b);
    }

    public static double ReadDouble(this IMemoryRegion r, long offset)
    {
        Span<byte> b = stackalloc byte[8];
        r.Read(offset, b);
        return BinaryPrimitives.ReadDoubleLittleEndian(b);
    }

    public static byte ReadByte(this IMemoryRegion r, long offset)
    {
        Span<byte> b = stackalloc byte[1];
        r.Read(offset, b);
        return b[0];
    }

    /// <summary>Null-terminated single-byte string (ASCII/UTF-8).</summary>
    public static string ReadUtf8(this IMemoryRegion r, long offset, int maxBytes)
    {
        var buffer = new byte[maxBytes];
        r.Read(offset, buffer);
        var end = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, end < 0 ? maxBytes : end).Trim();
    }

    /// <summary>Null-terminated UTF-16 string of at most <paramref name="maxChars"/> characters (Kunos "wchar_t[n]").</summary>
    public static string ReadUtf16(this IMemoryRegion r, long offset, int maxChars)
    {
        var buffer = new byte[maxChars * 2];
        r.Read(offset, buffer);
        var text = Encoding.Unicode.GetString(buffer);
        var end = text.IndexOf('\0');
        return (end < 0 ? text : text[..end]).Trim();
    }
}

/// <summary>A named Windows shared-memory block opened read-only.</summary>
public sealed class SharedMemoryRegion : IMemoryRegion
{
    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _view;

    private SharedMemoryRegion(MemoryMappedFile file, MemoryMappedViewAccessor view)
    {
        _file = file;
        _view = view;
    }

    public long Length => _view.Capacity;

    /// <summary>Opens an existing mapping. Returns null when the game is not running (mapping absent).</summary>
    public static SharedMemoryRegion? TryOpen(string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var file = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
            var view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            return new SharedMemoryRegion(file, view);
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Read(long offset, Span<byte> destination)
    {
        if (offset < 0 || offset + destination.Length > _view.Capacity)
            throw new ArgumentOutOfRangeException(nameof(offset));
        var rented = System.Buffers.ArrayPool<byte>.Shared.Rent(destination.Length);
        try
        {
            _view.ReadArray(offset, rented, 0, destination.Length);
            rented.AsSpan(0, destination.Length).CopyTo(destination);
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public void Dispose()
    {
        _view.Dispose();
        _file.Dispose();
    }
}

/// <summary>In-memory region used by tests and the developer simulator.</summary>
public sealed class ByteRegion(byte[] data) : IMemoryRegion
{
    public byte[] Data { get; } = data;
    public long Length => Data.Length;

    public void Read(long offset, Span<byte> destination) => Data.AsSpan((int)offset, destination.Length).CopyTo(destination);

    public void Dispose() { }
}
