# Finds where each enemy's eyes are in every frame of an animation and writes Content/data/eyes.json,
# used by GlowEffects to make the eyes glint gold in the dark while the soul is out.
#
# You mark the eyes once, on frame_000 of each animation (below). The script follows them through the other frames:
# - painted eyes (Wraith, Husk Brute, Grave Crawler have light cyan ones): in each frame it takes the eye-coloured
#   pixel closest to where the eye was in the frame before (at most 6 pixels away); none (a blink) = stays put;
# - eyes that are just dark sockets (Ghoul, Bone Caster): template matching. It cuts a small square around the eye
#   from frame_000 and, in each next frame, looks for the spot near the last one where that square fits best.
# - teal eyes (the starved Ghoul): simply the most blue-green pixel of the frame, wherever it is; none = no eye (null).
#
# Run:  powershell -ExecutionPolicy Bypass -File tools\find_eyes.ps1 [-Preview <folder>]
# -Preview saves eyes_<sprite>_<anim>.png sheets with the found eyes marked in red, to check them by eye.
# Run it again after changing enemy art. A wrong frame can be fixed by hand in eyes.json (x, y per frame).

param([string]$Preview = "")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$sprites = Join-Path $root "Content\sprites"

# sprite folder, animation folder, "painted", "teal" or "socket" (see above),
# eye x,y on frame_000 (pixels from the frame's top-left, as the art faces); two eyes = 4 numbers
$marks = @(
    @("ghoul",         "idle",   "socket",  @(20, 20)),
    @("ghoul",         "attack", "socket",  @(20, 20)),
    @("ghoul",         "hurt",   "socket",  @(20, 20)),
    @("ghoul_starved", "idle",   "teal",    @(37, 45)),
    @("ghoul_starved", "walk",   "teal",    @(37, 45)),
    @("ghoul_starved", "run",    "teal",    @(37, 45)),
    @("ghoul_starved", "jump",   "teal",    @(37, 25)),
    @("ghoul_starved", "fall",   "teal",    @(37, 30)),
    @("ghoul_starved", "land",   "teal",    @(37, 50)),
    @("ghoul_starved", "attack", "teal",    @(37, 45)),
    @("ghoul_starved", "attack_run", "teal", @(37, 45)),
    @("ghoul_starved", "hurt",   "teal",    @(37, 45)),
    @("wraith",        "idle",   "socket",  @(30, 19, 32, 20)),  # painted, but in another colour while it swoops
    @("wraith",        "attack", "socket",  @(30, 19, 32, 20)),
    @("wraith",        "hurt",   "socket",  @(30, 19, 32, 20)),
    @("husk_brute",    "idle",   "painted", @(28, 22)),
    @("husk_brute",    "attack", "painted", @(28, 22)),
    @("husk_brute",    "hurt",   "painted", @(22, 22)),        # its frame_000 differs from idle's
    @("bone_caster",   "idle",   "socket",  @(35, 14)),
    @("bone_caster",   "walk",   "socket",  @(35, 14)),
    @("bone_caster",   "hurt",   "socket",  @(35, 14)),
    @("grave_crawler", "idle",   "painted", @(59, 36)),
    @("grave_crawler", "walk",   "painted", @(59, 39)),
    @("grave_crawler", "attack", "painted", @(59, 36)),
    @("grave_crawler", "hurt",   "painted", @(59, 36)),
    @("spitting_skull", "hover", "socket", @(37, 35)),
    @("ravager",       "idle",   "socket",  @(30, 46)),
    @("ravager",       "run",    "socket",  @(30, 46)),
    @("censer_nun",    "idle",   "socket",  @(44, 37)),
    @("censer_nun",    "walk",   "socket",  @(44, 37)),
    @("bone_priest",   "idle",   "socket",  @(39, 53, 42, 53)),
    @("bone_priest",   "walk",   "socket",  @(39, 53, 42, 53)),
    @("bone_priest",   "summon_loop", "socket", @(53, 40, 57, 40))
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class EyeTracker
{
    const int R = 6;      // template is (2R+1) squared, around the eye
    const int Search = 9; // how far the head may move between two frames

    static int[] Pixels(Bitmap b)
    {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var px = new int[b.Width * b.Height];
        Marshal.Copy(data.Scan0, px, 0, px.Length);
        b.UnlockBits(data);
        return px;
    }

    static int At(int[] px, int w, int h, int x, int y) { return x < 0 || y < 0 || x >= w || y >= h ? 0 : px[y * w + x]; }

    static long Cost(int[] a, int[] b, int w, int h, int ax, int ay, int bx, int by)
    {
        long sum = 0;
        for (int dy = -R; dy <= R; dy++)
        for (int dx = -R; dx <= R; dx++)
        {
            int p = At(a, w, h, ax + dx, ay + dy), q = At(b, w, h, bx + dx, by + dy);
            int pa = (p >> 24) & 255, qa = (q >> 24) & 255;
            if (pa < 128 && qa < 128) continue;              // both empty
            if (pa < 128 || qa < 128) { sum += 3 * 255 * 255; continue; } // shape mismatch
            for (int s = 0; s < 24; s += 8) { int d = ((p >> s) & 255) - ((q >> s) & 255); sum += d * d; }
        }
        return sum;
    }

    static bool EyeColoured(int p)
    {
        int a = (p >> 24) & 255, r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
        return a >= 128 && b >= 170 && g >= 160 && b - r >= 40;
    }

    public static int[][] Teal(string[] files)
    {
        var result = new int[files.Length][];
        for (int i = 0; i < files.Length; i++)
        {
            var bmp = new Bitmap(files[i]);
            int w = bmp.Width;
            var px = Pixels(bmp);
            bmp.Dispose();
            int best = 60;
            for (int k = 0; k < px.Length; k++)
            {
                int p = px[k], score = Math.Min((p >> 8) & 255, p & 255) - ((p >> 16) & 255);
                if (((p >> 24) & 255) >= 128 && score > best) { best = score; result[i] = new[] { k % w, k / w }; }
            }
        }
        return result;
    }

    /// <summary>
    /// Eye position (x, y) in every frame, following frame 0's mark. Painted eyes: the eye-coloured pixel closest
    /// to the last position, or the last position during a blink. Socket eyes: template matching.
    /// </summary>
    public static int[][] Track(string[] files, int x0, int y0, bool painted)
    {
        var first = new Bitmap(files[0]);
        var tpl = Pixels(first);
        first.Dispose();
        var result = new int[files.Length][];
        int px = x0, py = y0;
        for (int i = 0; i < files.Length; i++)
        {
            var bmp = new Bitmap(files[i]);
            int w = bmp.Width, h = bmp.Height;
            var cur = Pixels(bmp);
            bmp.Dispose();

            int bx = px, by = py;
            bool found = false;
            if (painted)
            {
                const int reach = 6; // a painted eye never jumps far; anything further is another cyan bit (the Brute's rune)
                int best = int.MaxValue;
                found = true;        // a blink keeps the last position
                for (int y = Math.Max(0, py - reach); y <= Math.Min(h - 1, py + reach); y++)
                for (int x = Math.Max(0, px - reach); x <= Math.Min(w - 1, px + reach); x++)
                {
                    if (!EyeColoured(cur[y * w + x])) continue;
                    int d = (x - px) * (x - px) + (y - py) * (y - py);
                    if (d < best) { best = d; bx = x; by = y; }
                }
            }
            if (!found)
            {
                long best = long.MaxValue;
                for (int dy = -Search; dy <= Search; dy++)
                for (int dx = -Search; dx <= Search; dx++)
                {
                    long c = Cost(tpl, cur, w, h, x0, y0, px + dx, py + dy) + (dx * dx + dy * dy) * 40; // prefer small moves
                    if (c < best) { best = c; bx = px + dx; by = py + dy; }
                }
            }
            px = bx; py = by;
            result[i] = new[] { px, py };
        }
        return result;
    }
}
"@

$json = [ordered]@{}
foreach ($m in $marks) {
    $folder, $anim, $kind, $eye = $m
    $files = @(Get-ChildItem (Join-Path $sprites "$folder\$anim") -Filter *.png | Sort-Object Name | ForEach-Object FullName)
    $track = if ($kind -eq "teal") { [EyeTracker]::Teal($files) } else { [EyeTracker]::Track($files, $eye[0], $eye[1], $kind -eq "painted") }
    $frames = @()
    foreach ($p in $track) {
        if ($null -eq $p) { $frames += ,$null; continue }
        $dx = $p[0] - $eye[0]; $dy = $p[1] - $eye[1]
        $pts = @($p[0], $p[1])
        if ($eye.Count -ge 4) { $pts += @(($eye[2] + $dx), ($eye[3] + $dy)) }
        $frames += ,$pts
    }
    if (-not $json.Contains($folder)) { $json[$folder] = [ordered]@{} }
    $json[$folder][$anim] = $frames
    Write-Host "$folder/$anim : $($files.Count) frames"

    if ($Preview) {
        New-Item -ItemType Directory -Force $Preview | Out-Null
        $s = 5; $cols = 6
        $img0 = [System.Drawing.Image]::FromFile($files[0]); $w = $img0.Width; $h = $img0.Height; $img0.Dispose()
        $rows = [math]::Ceiling($files.Count / $cols)
        $bmp = New-Object System.Drawing.Bitmap ($w * $s * $cols), ($h * $s * $rows)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'
        $g.Clear([System.Drawing.Color]::FromArgb(70, 70, 85))
        for ($i = 0; $i -lt $files.Count; $i++) {
            $ox = ($i % $cols) * $w * $s; $oy = [math]::Floor($i / $cols) * $h * $s
            $img = [System.Drawing.Image]::FromFile($files[$i]); $g.DrawImage($img, $ox, $oy, $w * $s, $h * $s); $img.Dispose()
            $pts = $frames[$i]
            if ($null -eq $pts) { continue }
            $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::Yellow), 2
            for ($k = 0; $k + 1 -lt $pts.Count; $k += 2) {
                $g.DrawRectangle($pen, $ox + $pts[$k] * $s - 2, $oy + $pts[$k + 1] * $s - 2, $s + 3, $s + 3)
            }
        }
        $bmp.Save((Join-Path $Preview "eyes_${folder}_$anim.png")); $bmp.Dispose(); $g.Dispose()
    }
}

# Write compact JSON: one line per animation
$lines = @("// Made by tools/find_eyes.ps1: eye positions in every frame (PNG files in name order, frame_000 first),"
           "// x, y in frame pixels as the art faces (x2, y2 for a second eye) GlowEffects lights them gold in the dark.",
           "{")
$folders = @($json.Keys)
for ($f = 0; $f -lt $folders.Count; $f++) {
    $lines += "  `"$($folders[$f])`": {"
    $anims = @($json[$folders[$f]].Keys)
    for ($a = 0; $a -lt $anims.Count; $a++) {
        $list = ($json[$folders[$f]][$anims[$a]] | ForEach-Object { if ($null -eq $_) { "null" } else { "[" + ($_ -join ", ") + "]" } }) -join ", "
        $lines += "    `"$($anims[$a])`": [$list]" + $(if ($a -lt $anims.Count - 1) { "," } else { "" })
    }
    $lines += "  }" + $(if ($f -lt $folders.Count - 1) { "," } else { "" })
}
$lines += "}"
$out = Join-Path $root "Content\data\eyes.json"
[System.IO.File]::WriteAllLines($out, $lines)
Write-Host "wrote $out"
