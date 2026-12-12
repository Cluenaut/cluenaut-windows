namespace Cluenaut.Tray.Tests;

public sealed class AtomicFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("atomic-file-tests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string PathOf(string name) => Path.Combine(_folder, name);

    [Fact]
    public void WritesTheBytesAndLeavesNoTemporaryFile()
    {
        var path = PathOf("a.bin");

        AtomicFile.WriteAllBytes(path, [1, 2, 3]);

        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFiles(_folder));
    }

    [Fact]
    public void ReplacesWhatWasThere()
    {
        var path = PathOf("a.bin");
        File.WriteAllBytes(path, [9, 9, 9, 9, 9]);

        AtomicFile.WriteAllBytes(path, [1]);

        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(path));
    }

    [Fact]
    public void WritesTextAsUtf8WithoutAByteOrderMark()
    {
        var path = PathOf("a.json");

        AtomicFile.WriteAllText(path, "é{}");

        Assert.Equal(new byte[] { 0xC3, 0xA9, 0x7B, 0x7D }, File.ReadAllBytes(path));
    }

    [Fact]
    public void CopiesAFileAndLeavesNoTemporaryFile()
    {
        var from = PathOf("from.bin");
        var to = PathOf("to.bin");
        File.WriteAllBytes(from, [4, 5]);

        AtomicFile.Copy(from, to);

        Assert.Equal(new byte[] { 4, 5 }, File.ReadAllBytes(to));
        Assert.Equal(new byte[] { 4, 5 }, File.ReadAllBytes(from));
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void KeepsTheOldFileWhenTheCopyFails()
    {
        var to = PathOf("to.bin");
        File.WriteAllBytes(to, [7]);

        Assert.ThrowsAny<IOException>(() => AtomicFile.Copy(PathOf("missing.bin"), to));

        Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(to));
    }
}
