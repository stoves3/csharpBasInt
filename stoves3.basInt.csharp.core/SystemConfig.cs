using System;
using System.Collections.Generic;
using System.Drawing;

namespace stoves3.basInt.csharp.core
{
    public enum CpuProfileId
    {
        IbmPcXt8088,
        IbmPcAt80286,
        Intel386Dx33,
        Intel486Dx266,
        Pentium133,
        PentiumII233,
        PentiumII450,
        PentiumIII733,
        PentiumIII1000,
        PentiumIII1400,
        ModernTurbo
    }

    public enum MonitorProfileId
    {
        VgaColor,
        EgaColor,
        CgaColor,
        HerculesGreen,
        MdaAmber
    }

    public class CpuProfile
    {
        public CpuProfileId Id { get; init; }
        public string Name { get; init; }
        public string Era { get; init; }
        public double ClockMhz { get; init; }
        public int StatementsPerSecond { get; init; }
        public int ConventionalRamKb { get; init; }
        public string Description { get; init; }
    }

    public class MonitorProfile
    {
        public MonitorProfileId Id { get; init; }
        public string Name { get; init; }
        public Adapter Adapter { get; init; }
        public int VideoRamKb { get; init; }
        public int MaxColors { get; init; }
        public bool IsMonochrome { get; init; }
        public string PhosphorHex { get; init; }
        public string BackgroundHex { get; init; }
        public string SegmentAddress { get; init; }
        public string Description { get; init; }
        public int[] SupportedScreenModes { get; init; }
    }

    public class SystemConfig
    {
        public CpuProfileId CpuProfileId { get; set; } = CpuProfileId.Intel386Dx33;
        public MonitorProfileId MonitorProfileId { get; set; } = MonitorProfileId.VgaColor;
        public bool PcSpeakerEnabled { get; set; } = true;
        public double PcSpeakerVolume { get; set; } = 0.25;
        public bool SoundCardEnabled { get; set; } = true;
        public double SoundCardVolume { get; set; } = 0.50;
        public bool CrtScanlines { get; set; } = true;
        public bool AuthenticSleepTiming { get; set; } = true;
        public double SpeedMultiplier { get; set; } = 1.0;

        public CpuProfile ActiveCpu => CpuPresets[CpuProfileId];
        public MonitorProfile ActiveMonitor => MonitorPresets[MonitorProfileId];

        /// <summary>
        /// Effective statements-per-second target (0 = unlimited/turbo).
        /// </summary>
        public double EffectiveStatementsPerSecond
        {
            get
            {
                if (ActiveCpu.StatementsPerSecond <= 0) return 0;
                return Math.Max(20, ActiveCpu.StatementsPerSecond * Math.Clamp(SpeedMultiplier, 0.1, 20.0));
            }
        }

        /// <summary>
        /// Scales SLEEP durations when user toggles fast mode or speed multiplier.
        /// </summary>
        public int ScaleSleepMilliseconds(int baseMs)
        {
            if (baseMs <= 0) return 0;
            if (!AuthenticSleepTiming) return Math.Min(120, Math.Max(15, baseMs / 12));
            if (CpuProfileId == CpuProfileId.ModernTurbo && SpeedMultiplier > 1.0)
            {
                return Math.Max(10, (int)(baseMs / SpeedMultiplier));
            }
            return baseMs;
        }

        public static readonly IReadOnlyDictionary<CpuProfileId, CpuProfile> CpuPresets =
            new Dictionary<CpuProfileId, CpuProfile>
            {
                [CpuProfileId.IbmPcXt8088] = new CpuProfile
                {
                    Id = CpuProfileId.IbmPcXt8088,
                    Name = "IBM PC/XT — 8088 @ 4.77 MHz",
                    Era = "1983",
                    ClockMhz = 4.77,
                    StatementsPerSecond = 260,
                    ConventionalRamKb = 640,
                    Description = "Original IBM PC/XT cadence. Visible line-by-line text draw and classic slow BASIC loops."
                },
                [CpuProfileId.IbmPcAt80286] = new CpuProfile
                {
                    Id = CpuProfileId.IbmPcAt80286,
                    Name = "IBM PC/AT — 80286 @ 12 MHz",
                    Era = "1986",
                    ClockMhz = 12.0,
                    StatementsPerSecond = 950,
                    ConventionalRamKb = 640,
                    Description = "Mid-80s AT workstation speed. Snappy menus with nostalgic screen redraw rhythm."
                },
                [CpuProfileId.Intel386Dx33] = new CpuProfile
                {
                    Id = CpuProfileId.Intel386Dx33,
                    Name = "386DX @ 33 MHz (QBasic 1.1 Era)",
                    Era = "1991",
                    ClockMhz = 33.0,
                    StatementsPerSecond = 3200,
                    ConventionalRamKb = 640,
                    Description = "Quintessential MS-DOS 5.0 / QBasic 1.1 home PC. Balanced timing for 1990s games like CRAZYKNT.BAS."
                },
                [CpuProfileId.Intel486Dx266] = new CpuProfile
                {
                    Id = CpuProfileId.Intel486Dx266,
                    Name = "486DX2 @ 66 MHz",
                    Era = "1993",
                    ClockMhz = 66.0,
                    StatementsPerSecond = 8500,
                    ConventionalRamKb = 640,
                    Description = "Fast DOS gaming PC. Instant text rendering with accurate real-time SLEEP & PLAY pacing."
                },
                [CpuProfileId.Pentium133] = new CpuProfile
                {
                    Id = CpuProfileId.Pentium133,
                    Name = "Pentium @ 133 MHz",
                    Era = "1995",
                    ClockMhz = 133.0,
                    StatementsPerSecond = 22000,
                    ConventionalRamKb = 640,
                    Description = "Late-DOS / Windows 95 powerhouse (the exact year CRAZYKNT.BAS was written!)."
                },
                [CpuProfileId.PentiumII233] = new CpuProfile
                {
                    Id = CpuProfileId.PentiumII233,
                    Name = "Pentium II @ 233 MHz",
                    Era = "1997",
                    ClockMhz = 233.0,
                    StatementsPerSecond = 45000,
                    ConventionalRamKb = 640,
                    Description = "Klamath Slot 1 desktop (Windows 95 OSR2 / DOS). Smooth VGA Mode 13h sprite & paint apps."
                },
                [CpuProfileId.PentiumII450] = new CpuProfile
                {
                    Id = CpuProfileId.PentiumII450,
                    Name = "Pentium II @ 450 MHz",
                    Era = "1998",
                    ClockMhz = 450.0,
                    StatementsPerSecond = 120000,
                    ConventionalRamKb = 640,
                    Description = "Top-bin Deschutes Slot 1 Pentium II (100 MHz FSB). Rapid redraws for late-90s QuickBasic games and editors."
                },
                [CpuProfileId.PentiumIII733] = new CpuProfile
                {
                    Id = CpuProfileId.PentiumIII733,
                    Name = "Pentium III @ 733 MHz (133 MHz FSB)",
                    Era = "1999",
                    ClockMhz = 733.0,
                    StatementsPerSecond = 220000,
                    ConventionalRamKb = 640,
                    Description = "Coppermine Pentium III with 133 MHz FSB (Windows 98 SE / DOS era). Fast Mode 13h sprite & effect loops."
                },
                [CpuProfileId.PentiumIII1000] = new CpuProfile
                {
                    Id = CpuProfileId.PentiumIII1000,
                    Name = "Pentium III @ 1 GHz (133 MHz FSB)",
                    Era = "2000",
                    ClockMhz = 1000.0,
                    StatementsPerSecond = 320000,
                    ConventionalRamKb = 640,
                    Description = "Coppermine 1 GHz Pentium III (133 MHz FSB). Smooth high-rate QBasic/QuickBasic animation and audio."
                },
                [CpuProfileId.PentiumIII1400] = new CpuProfile
                {
                    Id = CpuProfileId.PentiumIII1400,
                    Name = "Pentium III @ 1.4 GHz (133 MHz FSB)",
                    Era = "2001",
                    ClockMhz = 1400.0,
                    StatementsPerSecond = 480000,
                    ConventionalRamKb = 640,
                    Description = "Tualatin Pentium III-S flagship (133 MHz FSB). Peak authentic late-Pentium III DOS speed."
                },
                [CpuProfileId.ModernTurbo] = new CpuProfile
                {
                    Id = CpuProfileId.ModernTurbo,
                    Name = "Turbo / Unlimited (Host .NET)",
                    Era = "Modern",
                    ClockMhz = 3600.0,
                    StatementsPerSecond = 0,
                    ConventionalRamKb = 640,
                    Description = "Runs at full .NET host speed with no artificial CPU throttling."
                }
            };

        public static readonly IReadOnlyDictionary<MonitorProfileId, MonitorProfile> MonitorPresets =
            new Dictionary<MonitorProfileId, MonitorProfile>
            {
                [MonitorProfileId.VgaColor] = new MonitorProfile
                {
                    Id = MonitorProfileId.VgaColor,
                    Name = "VGA Color CRT (IBM 8513)",
                    Adapter = Adapter.VGA,
                    VideoRamKb = 256,
                    MaxColors = 256,
                    IsMonochrome = false,
                    PhosphorHex = "#FFFFFF",
                    BackgroundHex = "#08090C",
                    SegmentAddress = "B800:0000",
                    Description = "Standard 16-color text & 256-color Mode 13h graphics, 256 KB VRAM.",
                    SupportedScreenModes = new[] { 0, 1, 2, 7, 8, 9, 10, 11, 12, 13 }
                },
                [MonitorProfileId.EgaColor] = new MonitorProfile
                {
                    Id = MonitorProfileId.EgaColor,
                    Name = "EGA Color CRT (IBM 5154)",
                    Adapter = Adapter.EGA,
                    VideoRamKb = 128,
                    MaxColors = 16,
                    IsMonochrome = false,
                    PhosphorHex = "#FFFFFF",
                    BackgroundHex = "#07090D",
                    SegmentAddress = "B800:0000",
                    Description = "Enhanced Graphics Adapter: crisp 16-color 80x25/80x43 text and 640x350 graphics, 128 KB VRAM.",
                    SupportedScreenModes = new[] { 0, 1, 2, 7, 8, 9, 10 }
                },
                [MonitorProfileId.CgaColor] = new MonitorProfile
                {
                    Id = MonitorProfileId.CgaColor,
                    Name = "CGA Color CRT (IBM 5153)",
                    Adapter = Adapter.CGA,
                    VideoRamKb = 16,
                    MaxColors = 16,
                    IsMonochrome = false,
                    PhosphorHex = "#FFFFFF",
                    BackgroundHex = "#0A0908",
                    SegmentAddress = "B800:0000",
                    Description = "Color Graphics Adapter: classic 16 KB VRAM, 40x25/80x25 text and 4-color 320x200 modes.",
                    SupportedScreenModes = new[] { 0, 1, 2 }
                },
                [MonitorProfileId.HerculesGreen] = new MonitorProfile
                {
                    Id = MonitorProfileId.HerculesGreen,
                    Name = "Hercules Monochrome (P39 Green)",
                    Adapter = Adapter.Hercules,
                    VideoRamKb = 64,
                    MaxColors = 2,
                    IsMonochrome = true,
                    PhosphorHex = "#33FF66",
                    BackgroundHex = "#041108",
                    SegmentAddress = "B000:0000",
                    Description = "High-contrast green phosphor monochrome monitor with 64 KB VRAM & SCREEN 3 (720x348).",
                    SupportedScreenModes = new[] { 0, 3 }
                },
                [MonitorProfileId.MdaAmber] = new MonitorProfile
                {
                    Id = MonitorProfileId.MdaAmber,
                    Name = "MDA Monochrome (P3 Amber)",
                    Adapter = Adapter.MDPA,
                    VideoRamKb = 4,
                    MaxColors = 2,
                    IsMonochrome = true,
                    PhosphorHex = "#FFB000",
                    BackgroundHex = "#120B02",
                    SegmentAddress = "B000:0000",
                    Description = "IBM Monochrome Display Adapter: warm amber phosphor, 80x25 text only, 4 KB VRAM.",
                    SupportedScreenModes = new[] { 0 }
                }
            };

        private static readonly Palette Vga256Palette = new Palette(ColorAttributes.TwoFiftySix, ColorDepth.d8Bit);

        /// <summary>
        /// Maps a QBasic 0..255 palette index to its effective CSS hex color for the active monitor profile.
        /// </summary>
        public string ResolveColorHex(int colorIndex, bool isBackground)
        {
            int idx = ((colorIndex % 256) + 256) % 256;
            var mon = ActiveMonitor;

            if (mon.Id == MonitorProfileId.HerculesGreen)
            {
                if (idx == 0) return "#041108";
                if (isBackground) return (idx % 16) >= 8 ? "#1B6B33" : "#0E3D1C";
                return (idx % 16) >= 8 ? "#66FF99" : "#2CD95B";
            }

            if (mon.Id == MonitorProfileId.MdaAmber)
            {
                if (idx == 0) return "#120B02";
                if (isBackground) return (idx % 16) >= 8 ? "#7A4F00" : "#3E2600";
                return (idx % 16) >= 8 ? "#FFD24D" : "#EAA010";
            }

            if (idx < 16) return Vga16Hex[idx];
            var c = Vga256Palette.ColorValues[idx];
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }

        public static readonly string[] Vga16Hex = new[]
        {
            "#000000", // 0 Black
            "#0000AA", // 1 Blue
            "#00AA00", // 2 Green
            "#00AAAA", // 3 Cyan
            "#AA0000", // 4 Red
            "#AA00AA", // 5 Magenta
            "#AA5500", // 6 Brown
            "#AAAAAA", // 7 Light Gray / White
            "#555555", // 8 Dark Gray
            "#5555FF", // 9 Light Blue
            "#55FF55", // 10 Light Green
            "#55FFFF", // 11 Light Cyan
            "#FF5555", // 12 Light Red
            "#FF55FF", // 13 Light Magenta
            "#FFFF55", // 14 Yellow
            "#FFFFFF"  // 15 Bright White
        };

        public static Color GetVga16Color(int index)
        {
            int idx = ((index % 16) + 16) % 16;
            string hex = Vga16Hex[idx];
            return Color.FromArgb(
                Convert.ToInt32(hex.Substring(1, 2), 16),
                Convert.ToInt32(hex.Substring(3, 2), 16),
                Convert.ToInt32(hex.Substring(5, 2), 16));
        }
    }
}
