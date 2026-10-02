using System;
using System.Collections.Generic;
using System.Linq;
using VSR.Models;

namespace VSR.Helpers;

internal static class IndicatorRowLayout
{
    public static void Measure(IndicatorItem ind, IReadOnlyList<ColumnHeaderInfo> headers, double nameColumnWidth)
    {
        double nameColWidth = nameColumnWidth > 50 ? nameColumnWidth : 400;
        // Reserve a separate footer for the character counter in editable string cells.
        double maxH = ind.IsEditable && headers.Any(h => h.IsStringColumn) ? 52 : 38;

        // 1. Đo độ cao của cột Tên chỉ tiêu / Nhiệm vụ
        if (!string.IsNullOrWhiteSpace(ind.IndName))
        {
            double indentOffset = ind.Level * 16 + 28;
            double availWidth = Math.Max(50, nameColWidth - indentOffset);
            double h = EstimateTextHeight(ind.IndName, availWidth);
            if (h > maxH) maxH = h;
        }

        // 2. Đo độ cao của tất cả các cột dữ liệu động (Mô tả 1, Mô tả 2, Sản phẩm, ...)
        foreach (var header in headers)
        {
            var val = ind.GetColumnValue(header.FldCode);
            if (!string.IsNullOrWhiteSpace(val) && val != "-")
            {
                double colW = header.ColWidth > 60 ? header.ColWidth : (header.IsStringColumn ? 220 : 160);
                double h = EstimateTextHeight(val, colW);
                if (ind.IsEditable && header.IsStringColumn) h += 14;
                if (h > maxH) maxH = h;
            }
        }

        ind.CalculatedRowHeight = Math.Max(38, Math.Ceiling(maxH));
    }

    private static double EstimateTextHeight(string text, double colWidth)
    {
        if (string.IsNullOrWhiteSpace(text)) return 38;

        // Trừ padding lề trái phải (khoảng 16px)
        double availWidth = Math.Max(30, colWidth - 16);

        // Ký tự tiếng Việt với font 12pt có chiều rộng trung bình ~7.0px
        double charsPerLine = Math.Max(4, availWidth / 7.0);

        var paragraphs = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int totalLines = 0;

        foreach (var p in paragraphs)
        {
            if (string.IsNullOrEmpty(p))
            {
                totalLines += 1;
                continue;
            }

            var words = p.Split(' ');
            double currentLineChars = 0;
            int linesInPara = 1;

            foreach (var word in words)
            {
                double wordLen = word.Length;
                if (currentLineChars + wordLen > charsPerLine)
                {
                    if (currentLineChars > 0)
                    {
                        linesInPara++;
                        currentLineChars = wordLen + 1;
                    }
                    else
                    {
                        int extra = (int)Math.Ceiling(wordLen / charsPerLine);
                        linesInPara += Math.Max(1, extra);
                        currentLineChars = 0;
                    }
                }
                else
                {
                    currentLineChars += wordLen + 1;
                }
            }

            totalLines += linesInPara;
        }

        // Chiều cao mỗi dòng ~20px + khoảng đệm trên dưới 16px
        double calculatedHeight = (totalLines * 20.0) + 16;
        return Math.Max(38, calculatedHeight);
    }

}
