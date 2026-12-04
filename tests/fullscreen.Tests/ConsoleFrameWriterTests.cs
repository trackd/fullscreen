using System.Text;
using fullscreen.Hosting;
using fullscreen.Media;

namespace fullscreen.Tests;

[TestClass]
public sealed class ConsoleFrameWriterTests {
    [TestMethod]
    public void CompleteKittyPacketsRemainSingleRawWritesWithinMixedFrames() {
        byte[] source = Enumerable.Range(0, 9000).Select(value => (byte)value).ToArray();
        string payload = TerminalImageWriter.Kitty(source, 20, 10, 123);
        string frame = "\x1b[2;3Hα" + payload + "\x1b[0m終";
        using var output = new CaptureStream();
        using var writer = new ConsoleFrameWriter(output);
        writer.Write(frame);
        writer.Flush();
        Assert.AreEqual(frame, Encoding.UTF8.GetString(output.ToArray()));
        var packets = output.Writes.Where(bytes => bytes.AsSpan().StartsWith("\x1b_G"u8)).ToArray();
        Assert.HasCount(3, packets);
        Assert.AreEqual(payload, string.Concat(packets.Select(Encoding.UTF8.GetString)));
        foreach (byte[] packet in packets) {
            Assert.IsTrue(packet.AsSpan().EndsWith("\x1b\\"u8));
            Assert.IsLessThanOrEqualTo(4300, packet.Length);
            Assert.DoesNotContain("\x1b_G", Encoding.UTF8.GetString(packet)[3..]);
        }
    }

    [TestMethod]
    public void InlineAndSixelSequencesRemainUnfragmentedAndUnchanged() {
        string[] payloads = [TerminalImageWriter.InlineImage(new byte[16000], 30, 20), "\x1bPq" + new string('?', 16000) + "\x1b\\"];
        foreach (string payload in payloads) {
            using var output = new CaptureStream();
            using var writer = new ConsoleFrameWriter(output);
            writer.Write(payload.AsSpan());
            writer.Flush();
            Assert.HasCount(1, output.Writes);
            Assert.AreEqual(payload, Encoding.UTF8.GetString(output.ToArray()));
        }
    }

    [TestMethod]
    public void FragmentedTextAndSurrogatesPreserveUtf8Encoding() {
        using var output = new MemoryStream();
        using var writer = new ConsoleFrameWriter(output);
        writer.Write('α');
        writer.Write('\ud83d');
        writer.Write(new[] { '\ude00', '終' }, 0, 2);
        writer.Write("\x1b_");
        writer.Write("Ga=d;\x1b");
        writer.Write('\\');
        writer.Flush();
        Assert.AreEqual("α😀終\x1b_Ga=d;\x1b\\", Encoding.UTF8.GetString(output.ToArray()));
    }

    [TestMethod]
    public void FlushCompletesInvalidSurrogatesWithoutWritingABom() {
        using var output = new MemoryStream();
        using var writer = new ConsoleFrameWriter(output);
        writer.Write('\ud83d');
        writer.Flush();
        writer.Write("ok");
        writer.Flush();
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("�ok"), output.ToArray());
    }

    [TestMethod]
    public void WarmPacketOutputReusesBuffersWithoutAllocating() {
        using var writer = new ConsoleFrameWriter(Stream.Null);
        string payload = TerminalImageWriter.Kitty(new byte[9000], 20, 10, 123);
        for (int i = 0; i < 10; i++) {
            writer.Write(payload);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) {
            writer.Write(payload);
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private sealed class CaptureStream : MemoryStream {
        internal List<byte[]> Writes { get; } = [];
        public override void Write(ReadOnlySpan<byte> buffer) {
            Writes.Add(buffer.ToArray());
            base.Write(buffer);
        }
    }
}
