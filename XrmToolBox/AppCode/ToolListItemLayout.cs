using System;

namespace XrmToolBox.AppCode
{
    /// <summary>
    /// Pure DPI-safe row height and Y-offset math for the tools list (#1358).
    /// </summary>
    public static class ToolListItemLayout
    {
        public static int ComputeRowHeight(bool largeIcons, int titleFontHeight, int detailFontHeight)
        {
            int t = Math.Max(12, titleFontHeight);
            int d = Math.Max(10, detailFontHeight);
            int needed = largeIcons ? (t + 3 * d + 28) : (t + d + 16);
            int floor = largeIcons ? 100 : 50;
            return Math.Min(256, Math.Max(floor, needed));
        }

        public static int[] ComputeLargeRowYOffsets(int boundsY, int boundsHeight, int titleFontHeight, int detailFontHeight)
        {
            int t = Math.Max(12, titleFontHeight);
            int d = Math.Max(10, detailFontHeight);
            int y0 = boundsY + 6;
            int y1 = y0 + t + 4;
            int y2 = y1 + d + 4;
            int y3 = y2 + d + 4;
            return new int[] { y0, y1, y2, y3 };
        }

        public static int[] ComputeSmallRowYOffsets(int boundsY, int boundsHeight, int titleFontHeight, int detailFontHeight)
        {
            int t = Math.Max(12, titleFontHeight);
            int d = Math.Max(10, detailFontHeight);
            int contentHeight = t + 4 + d;
            int topPad = Math.Max(4, (boundsHeight - contentHeight) / 2);
            int y0 = boundsY + topPad;
            int y1 = y0 + t + 4;
            return new int[] { y0, y1 };
        }
    }
}
