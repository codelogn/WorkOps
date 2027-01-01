namespace WinWork.Core.FileSharing;

/// <summary>
/// The symbols on the Computer chat's buttons, as outlines on a 24×24 grid (stroke 2, round ends). Drawn by the windows
/// themselves, so they look the same on Windows and Mac and need no symbol font.
/// </summary>
/// <remarks>
/// From Feather Icons (https://feathericons.com), with its lines, circles and rectangles written as paths.
/// <code>
/// The MIT License (MIT)
///
/// Copyright (c) 2013-2023 Cole Bemis
///
/// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
/// documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
/// rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
/// persons to whom the Software is furnished to do so, subject to the following conditions:
///
/// The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
/// Software.
///
/// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
/// WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
/// COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
/// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
/// </code>
/// </remarks>
public static class ChatIcons
{
    /// <summary>A paper plane.</summary>
    public const string Send = "M22 2 L11 13 M22 2 L15 22 L11 13 L2 9 Z";
    public const string Paperclip = "M21.44 11.05 l-9.19 9.19 a6 6 0 0 1 -8.49 -8.49 l9.19 -9.19 a4 4 0 0 1 5.66 5.66 l-9.2 9.19 a2 2 0 0 1 -2.83 -2.83 l8.49 -8.48";
    public const string Folder = "M22 19 a2 2 0 0 1 -2 2 H4 a2 2 0 0 1 -2 -2 V5 a2 2 0 0 1 2 -2 h5 l2 3 h9 a2 2 0 0 1 2 2 Z";
    public const string FolderPlus = Folder + " M12 11 V17 M9 14 H15";
    /// <summary>Two sheets.</summary>
    public const string Copy = "M11 9 h9 a2 2 0 0 1 2 2 v9 a2 2 0 0 1 -2 2 h-9 a2 2 0 0 1 -2 -2 v-9 a2 2 0 0 1 2 -2 Z M5 15 H4 a2 2 0 0 1 -2 -2 V4 a2 2 0 0 1 2 -2 h9 a2 2 0 0 1 2 2 v1";
    /// <summary>An arrow out of a box.</summary>
    public const string Open = "M18 13 v6 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 V8 a2 2 0 0 1 2 -2 h6 M15 3 H21 V9 M10 14 L21 3";
    /// <summary>A cross in a circle.</summary>
    public const string Stop = "M2 12 a10 10 0 1 0 20 0 a10 10 0 1 0 -20 0 M15 9 L9 15 M9 9 L15 15";
    public const string Again = "M23 4 V10 H17 M20.49 15 a9 9 0 1 1 -2.12 -9.36 L23 10";
    /// <summary>A pencil.</summary>
    public const string Rename = "M17 3 a2.828 2.828 0 1 1 4 4 L7.5 20.5 L2 22 L3.5 16.5 Z";
    /// <summary>A circle struck through, as on a "no entry" sign.</summary>
    public const string Block = "M2 12 a10 10 0 1 0 20 0 a10 10 0 1 0 -20 0 M4.93 4.93 L19.07 19.07";
    /// <summary>A trash can.</summary>
    public const string Delete = "M3 6 H21 M19 6 v14 a2 2 0 0 1 -2 2 H7 a2 2 0 0 1 -2 -2 V6 M8 6 V4 a2 2 0 0 1 2 -2 h4 a2 2 0 0 1 2 2 v2 M10 11 V17 M14 11 V17";

    /// <summary>Two people.</summary>
    public const string Group = "M17 21 v-2 a4 4 0 0 0 -4 -4 H5 a4 4 0 0 0 -4 4 v2 M5 7 a4 4 0 1 0 8 0 a4 4 0 1 0 -8 0 M23 21 v-2 a4 4 0 0 0 -3 -3.87 M16 3.13 a4 4 0 0 1 0 7.75";
    /// <summary>A person and a plus.</summary>
    public const string GroupPlus = "M16 21 v-2 a4 4 0 0 0 -4 -4 H5 a4 4 0 0 0 -4 4 v2 M4.5 7 a4 4 0 1 0 8 0 a4 4 0 1 0 -8 0 M20 8 V14 M23 11 H17";
    /// <summary>An arrow that turns back.</summary>
    public const string Reply = "M9 14 L4 9 L9 4 M20 20 v-7 a4 4 0 0 0 -4 -4 H4";
    /// <summary>A bookmark; Feather has no pushpin.</summary>
    public const string Pin = "M19 21 L12 16 L5 21 V5 a2 2 0 0 1 2 -2 h10 a2 2 0 0 1 2 2 Z";
    /// <summary>A bell, for a chat that tells about its messages.</summary>
    public const string Bell = "M18 8 A6 6 0 0 0 6 8 c0 7 -3 9 -3 9 h18 c0 0 -3 -2 -3 -9 M13.73 21 a2 2 0 0 1 -3.46 0";
    /// <summary>A bell struck through.</summary>
    public const string BellOff = "M13.73 21 a2 2 0 0 1 -3.46 0 M18.63 13 A17.89 17.89 0 0 1 18 8 M6.26 6.26 A5.86 5.86 0 0 0 6 8 c0 7 -3 9 -3 9 h14 M18 8 a6 6 0 0 0 -9.33 -5 M1 1 L23 23";
    /// <summary>A loudspeaker.</summary>
    public const string Sound = "M11 5 L6 9 H2 V15 H6 L11 19 Z M19.07 4.93 a10 10 0 0 1 0 14.14 M15.54 8.46 a5 5 0 0 1 0 7.07";
    public const string SoundOff = "M11 5 L6 9 H2 V15 H6 L11 19 Z M23 9 L17 15 M17 9 L23 15";
    /// <summary>A window with its title bar, and one that stays away.</summary>
    public const string Window = "M4 3 h16 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 h-16 a2 2 0 0 1 -2 -2 v-14 a2 2 0 0 1 2 -2 M2 9 H22";
    public const string WindowOff = "M8 3 h12 a2 2 0 0 1 2 2 v12 M19 21 h-15 a2 2 0 0 1 -2 -2 v-14 M2 9 H7 M13 9 H22 M1 1 L23 23";
    public const string Close = "M18 6 L6 18 M6 6 L18 18";

    public static IReadOnlyList<string> All { get; } = [Send, Paperclip, Folder, FolderPlus, Copy, Open, Stop, Again, Rename, Block, Delete, Group, GroupPlus, Reply, Pin, Bell, BellOff, Sound, SoundOff, Window, WindowOff, Close];
}
