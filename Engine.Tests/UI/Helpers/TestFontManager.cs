using Engine.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Engine.Tests.UI.Helpers
{
    internal sealed class TestFontManager : IFontManager
    {
        public FontHandle DefaultFont =>
            FontHandle.Invalid;

        public FontHandle Create(
            ReadOnlyMemory<byte> data,
            FontDescription description) =>
            throw new NotSupportedException();

        public bool Exists(
            FontHandle font) =>
            throw new NotSupportedException();

        public FontGlyph GetGlyph(
            FontHandle font,
            int codepoint) =>
            throw new NotSupportedException();

        public float GetKerning(
            FontHandle font,
            int leftCodepoint,
            int rightCodepoint) =>
            throw new NotSupportedException();

        public FontMetrics GetMetrics(
            FontHandle font) =>
            throw new NotSupportedException();

        public void Destroy(
            FontHandle font) =>
            throw new NotSupportedException();

        public FontTextMetrics MeasureText(
            FontHandle font,
            string text) =>
            throw new NotSupportedException();
    }
}
