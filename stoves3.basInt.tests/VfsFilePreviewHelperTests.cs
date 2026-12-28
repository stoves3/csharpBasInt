using System.Text;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class VfsFilePreviewHelperTests
    {
        [Theory]
        [InlineData("LOGO.PNG", new byte[] { 137, 80, 78, 71 }, VfsPreviewKind.Image)]
        [InlineData("ANIM.GIF", new byte[] { 71, 73, 70, 56 }, VfsPreviewKind.Image)]
        [InlineData("PHOTO.JPG", new byte[] { 255, 216, 255, 224 }, VfsPreviewKind.Image)]
        [InlineData("ICON.SVG", new byte[] { 60, 115, 118, 103 }, VfsPreviewKind.Image)]
        [InlineData("TILE.BMP", new byte[] { 66, 77, 10, 0 }, VfsPreviewKind.Image)]
        [InlineData("README.TXT", new byte[] { 72, 101, 108, 108, 111 }, VfsPreviewKind.Text)]
        [InlineData("GAME.BAS", new byte[] { 80, 82, 73, 78, 84, 32, 49 }, VfsPreviewKind.Text)]
        [InlineData("DEFS.BI", new byte[] { 68, 73, 77, 32, 88 }, VfsPreviewKind.Text)]
        [InlineData("spd", new byte[] { 49, 50, 51, 44, 52, 53, 54 }, VfsPreviewKind.Text)]
        [InlineData("MUSIC.MID", new byte[] { 77, 84, 104, 100, 0, 0, 0, 6 }, VfsPreviewKind.None)]
        [InlineData("BLOB.EXE", new byte[] { 77, 90, 0, 0, 1, 2 }, VfsPreviewKind.None)]
        public void Classify_IdentifiesImagesTextAndBinaryCorrectly(string name, byte[] content, VfsPreviewKind expected)
        {
            var entry = new VirtualFileEntry
            {
                DriveLetter = 'C',
                Directory = "\\QBASIC",
                FileName = name,
                Content = content
            };
            Assert.Equal(expected, VfsFilePreviewHelper.Classify(entry));
        }

        [Fact]
        public void Classify_And_TryBuildImagePreview_DecodesMode13hAndBsaveHeaders()
        {
            // 63,999-byte Mode 13h .ssh screen capture (no header)
            var rawSsh = new byte[63999];
            rawSsh[0] = 4;
            var sshEntry = new VirtualFileEntry
            {
                DriveLetter = 'C',
                Directory = "\\VIDEO",
                FileName = "FRAME01.SSH",
                Content = rawSsh
            };
            Assert.Equal(VfsPreviewKind.Image, VfsFilePreviewHelper.Classify(sshEntry));

            var pal = new byte[256 * 3];
            pal[4 * 3] = 0xAA;
            bool ok = VfsFilePreviewHelper.TryBuildImagePreview(sshEntry, 13, 8, false, pal, out var preview);
            Assert.True(ok);
            Assert.NotNull(preview);
            Assert.True(preview.IsRetroDecoded);
            Assert.Equal(320, preview.Width);
            Assert.Equal(200, preview.Height);
            Assert.StartsWith("data:image/bmp;base64,", preview.DataUrl);

            // Native PNG image uses direct data:image/png;base64 URI
            var pngEntry = new VirtualFileEntry
            {
                DriveLetter = 'C',
                Directory = "\\QBASIC",
                FileName = "SPRITE.PNG",
                Content = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }
            };
            Assert.True(VfsFilePreviewHelper.TryBuildImagePreview(pngEntry, 13, 8, false, null, out var pngPreview));
            Assert.False(pngPreview.IsRetroDecoded);
            Assert.StartsWith("data:image/png;base64,", pngPreview.DataUrl);
        }

        [Fact]
        public void BuildTextPreview_DecodesCp437SplitsLinesAndTruncatesLargeFiles()
        {
            // CP437 0xC9 ('É') + 0xCD ('Í') + 0xBB ('»')
            var entry = new VirtualFileEntry
            {
                DriveLetter = 'C',
                Directory = "\\QBASIC",
                FileName = "BOX.BAS",
                Content = new byte[] { 0x50, 0x52, 0x49, 0x4E, 0x54, 0x20, 0x22, 0xC9, 0xCD, 0xBB, 0x22, 0x0D, 0x0A, 0x45, 0x4E, 0x44, 0x0D, 0x0A }
            };

            var preview = VfsFilePreviewHelper.BuildTextPreview(entry);
            Assert.Equal("CP437", preview.EncodingLabel);
            Assert.Equal(2, preview.TotalLineCount);
            Assert.False(preview.IsTruncated);
            Assert.Equal("PRINT \"╔═╗\"", preview.Lines[0]);
            Assert.Equal("END", preview.Lines[1]);

            var huge = new VirtualFileEntry
            {
                DriveLetter = 'C',
                Directory = "\\QBASIC",
                FileName = "HUGE.TXT",
                Content = Encoding.ASCII.GetBytes(new string('A', VfsFilePreviewHelper.MaxTextPreviewBytes + 500))
            };
            var hugePreview = VfsFilePreviewHelper.BuildTextPreview(huge);
            Assert.True(hugePreview.IsTruncated);
            Assert.Equal(VfsFilePreviewHelper.MaxTextPreviewBytes + 500, hugePreview.ByteLength);
        }
    }
}
