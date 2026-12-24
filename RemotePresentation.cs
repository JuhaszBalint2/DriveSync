using System;
using System.Collections.Generic;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using FontAwesome.Sharp;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// How one storage location is shown to the user: a name they chose, a description of
    /// what kind of place it is, and a mark to recognise it by.
    ///
    /// This exists because the lists used to describe every location with rclone's own
    /// backend identifier, so people saw "smb", "combine" or "opendrive" as the description
    /// of their own storage. Those are names for the software, not for the person using it.
    /// </summary>
    public partial class RemotePresentation : ObservableObject
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>rclone's backend identifier. Kept for the code, never shown as a label.</summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>What kind of place this is, in the user's language.</summary>
        public string KindLabel { get; set; } = string.Empty;

        public IconChar Icon { get; set; } = IconChar.FolderOpen;

        /// <summary>Background of the mark. Chosen per provider so a list is scannable.</summary>
        public Brush Tint { get; set; } = Brushes.Gray;

        /// <summary>Colour of the glyph itself; light, since every tint is a deep colour.</summary>
        public Brush GlyphBrush { get; set; } = Brushes.White;

        /// <summary>
        /// How full this location is, once the provider has answered. Empty until then, and
        /// empty for storage that keeps no quota of its own, such as a network share.
        /// </summary>
        [ObservableProperty]
        private string _spaceText = string.Empty;

        /// <summary>
        /// True while the provider is being asked. The answer takes a second or two and the
        /// row is already on screen, so it says it is working rather than staying blank.
        /// </summary>
        [ObservableProperty]
        private bool _isLoadingSpace;
    }

    /// <summary>
    /// Turns what a provider said about its room into one line a person can read.
    ///
    /// Backends answer differently: some give the total and how much of it is used, some only
    /// how much is left, some nothing at all. Showing whichever part is actually known beats
    /// insisting on all three, which is what used to leave every location except OneDrive
    /// blank. The wording lives here once because the choosers, the tiles and the storage list
    /// all show the same figure and should word it the same way.
    /// </summary>
    public static class RemoteSpaceText
    {
        public static string Describe(RemoteSpace space)
        {
            if (space == null)
            {
                return string.Empty;
            }

            if (space.Used.HasValue && space.Total.HasValue && space.Total > 0)
            {
                return string.Format(
                    LocalizationManager.Instance["SpaceUsedOfTotal"],
                    ByteSize.Format(space.Used.Value),
                    ByteSize.Format(space.Total.Value));
            }

            if (space.FreeOrDerived.HasValue)
            {
                return string.Format(
                    LocalizationManager.Instance["SpaceFreeOnly"],
                    ByteSize.Format(space.FreeOrDerived.Value));
            }

            if (space.Used.HasValue)
            {
                return string.Format(
                    LocalizationManager.Instance["SpaceUsedOnly"],
                    ByteSize.Format(space.Used.Value));
            }

            return string.Empty;
        }
    }

    public static class RemotePresentations
    {
        private static readonly Brush Glyph = Frozen("#EDF4F3");

        private class Look
        {
            public Look(string kindKey, IconChar icon, string tint)
            {
                KindKey = kindKey;
                Icon = icon;
                Tint = Frozen(tint);
            }

            public string KindKey { get; }
            public IconChar Icon { get; }
            public Brush Tint { get; }
        }

        // One entry per backend the application offers, plus the ones a user may already
        // have configured elsewhere. Anything unknown falls back to a neutral folder.
        private static readonly Dictionary<string, Look> Looks =
            new Dictionary<string, Look>(StringComparer.OrdinalIgnoreCase)
            {
                ["onedrive"]  = new Look("StorageKindOneDrive",     IconChar.Cloud,       "#0F4C81"),
                ["drive"]     = new Look("StorageKindGoogleDrive",  IconChar.GoogleDrive, "#1E6F43"),
                ["dropbox"]   = new Look("StorageKindDropbox",      IconChar.Dropbox,     "#0B4F8A"),
                ["box"]       = new Look("StorageKindBox",          IconChar.Cloud,       "#14508F"),
                ["pcloud"]    = new Look("StorageKindPcloud",       IconChar.Cloud,       "#1B5E8A"),
                ["mega"]      = new Look("StorageKindMega",         IconChar.Cloud,       "#8C2B2B"),
                ["opendrive"] = new Look("StorageKindOpenDrive",    IconChar.Cloud,       "#7A5320"),
                ["seafile"]   = new Look("StorageKindSeafile",      IconChar.Cloud,       "#2F5F7A"),
                ["b2"]        = new Look("StorageKindB2",           IconChar.Cloud,       "#8A3B1E"),
                ["s3"]        = new Look("StorageKindS3",           IconChar.Cloud,       "#7A4A1E"),
                ["azureblob"] = new Look("StorageKindAzure",        IconChar.Cloud,       "#1F4E79"),

                ["smb"]       = new Look("StorageKindNetworkShare", IconChar.Server,      "#3A4B52"),
                ["sftp"]      = new Look("StorageKindSftp",         IconChar.Server,      "#4A4458"),
                ["ftp"]       = new Look("StorageKindFtp",          IconChar.Server,      "#4A4458"),
                ["webdav"]    = new Look("StorageKindWebdav",       IconChar.Server,      "#3F4E63"),
                ["rsyncd"]    = new Look("StorageKindRsyncServer",  IconChar.Server,      "#3E4F3A"),
                ["http"]      = new Look("StorageKindHttp",         IconChar.Server,      "#3F4E63"),

                ["crypt"]     = new Look("StorageKindCrypt",        IconChar.Lock,        "#4A3F63"),
                ["combine"]   = new Look("StorageKindCombine",      IconChar.LayerGroup,  "#2E3A3C"),
                ["union"]     = new Look("StorageKindUnion",        IconChar.LayerGroup,  "#2E3A3C"),
                ["compress"]  = new Look("StorageKindCompress",     IconChar.FileZipper,  "#3F4A5C"),
                ["chunker"]   = new Look("StorageKindChunker",      IconChar.PuzzlePiece, "#3F4A5C"),
                ["hasher"]    = new Look("StorageKindHasher",       IconChar.Fingerprint, "#3C4A44"),
                ["alias"]     = new Look("StorageKindAlias",        IconChar.Link,        "#3C4A44"),
                ["local"]     = new Look("StorageKindLocal",        IconChar.HardDrive,   "#3A4446"),
            };

        public static RemotePresentation For(string name, string type, bool isLocalFolder = false)
        {
            // A folder on this computer is stored as an alias, and calling it a shortcut
            // would describe how it is built rather than what it is.
            var look = isLocalFolder
                ? Looks["local"]
                : !string.IsNullOrWhiteSpace(type) && Looks.TryGetValue(type, out var found)
                    ? found
                    : new Look("StorageKindOther", IconChar.FolderOpen, "#3A4446");

            return new RemotePresentation
            {
                Name = name ?? string.Empty,
                Type = type ?? string.Empty,
                KindLabel = LocalizationManager.Instance[look.KindKey],
                Icon = look.Icon,
                Tint = look.Tint,
                GlyphBrush = Glyph
            };
        }

        private static Brush Frozen(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
