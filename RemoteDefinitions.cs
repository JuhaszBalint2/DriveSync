using System.Collections.Generic;

namespace DriveSync.WPF.Services
{
    public enum RemoteFieldKind
    {
        /// <summary>Free text.</summary>
        Text,

        /// <summary>Masked entry; rclone obscures the value when the remote is written.</summary>
        Password,

        /// <summary>Picks one already configured remote.</summary>
        Remote,

        /// <summary>Ticks several already configured remotes.</summary>
        RemoteList,

        /// <summary>Picks one of a fixed set of values.</summary>
        Choice
    }

    public class RemoteFieldDefinition
    {
        /// <summary>
        /// The rclone config key. Keys beginning with two underscores are composed into
        /// another key by the dialog rather than written out on their own.
        /// </summary>
        public string Key { get; set; } = string.Empty;

        public string LabelKey { get; set; } = string.Empty;
        public RemoteFieldKind Kind { get; set; } = RemoteFieldKind.Text;
        public string DefaultValue { get; set; } = string.Empty;
        public bool Required { get; set; }

        /// <summary>Offers a "generate" button next to a password field.</summary>
        public bool CanGenerate { get; set; }

        public string HintKey { get; set; } = string.Empty;

        /// <summary>Raw values for <see cref="RemoteFieldKind.Choice"/>.</summary>
        public string[] Choices { get; set; } = System.Array.Empty<string>();

        /// <summary>Localization keys matching <see cref="Choices"/> one for one.</summary>
        public string[] ChoiceLabelKeys { get; set; } = System.Array.Empty<string>();
    }

    public class RemoteTypeDefinition
    {
        /// <summary>The rclone backend name, e.g. "crypt".</summary>
        public string Type { get; set; } = string.Empty;

        public string LabelKey { get; set; } = string.Empty;
        public string DescriptionKey { get; set; } = string.Empty;
        public RemoteFieldDefinition[] Fields { get; set; } = System.Array.Empty<RemoteFieldDefinition>();

        /// <summary>
        /// True when the provider authenticates in a browser. The dialog runs the sign in
        /// and stores the resulting token, so the user picks the account they want and
        /// nothing else is asked of them.
        /// </summary>
        public bool RequiresSignIn { get; set; }

        /// <summary>
        /// Settings written without asking. They answer the questions rclone would otherwise
        /// raise during setup, so the sign in is the only step the user sees.
        /// </summary>
        public Dictionary<string, string> FixedOptions { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>
    /// Describes the remote types the application can create, and the fields each one needs.
    /// The dialog builds its form from this, so adding a backend means adding an entry here
    /// rather than writing new UI.
    /// </summary>
    public static class RemoteDefinitions
    {
        /// <summary>Pseudo field: the folder inside the wrapped remote.</summary>
        public const string PathFieldKey = "__path";

        public static IReadOnlyList<RemoteTypeDefinition> All { get; } = new[]
        {
            new RemoteTypeDefinition
            {
                Type = "onedrive",
                LabelKey = "RemoteTypeOneDrive",
                DescriptionKey = "RemoteTypeOneDriveDescription",
                RequiresSignIn = true,
                // Answers the "which kind of drive" question so sign in is the only step.
                FixedOptions = new Dictionary<string, string> { { "drive_type", "personal" } }
            },

            new RemoteTypeDefinition
            {
                Type = "drive",
                LabelKey = "RemoteTypeGoogleDrive",
                DescriptionKey = "RemoteTypeGoogleDriveDescription",
                RequiresSignIn = true,
                FixedOptions = new Dictionary<string, string> { { "scope", "drive" } }
            },

            new RemoteTypeDefinition
            {
                Type = "dropbox",
                LabelKey = "RemoteTypeDropbox",
                DescriptionKey = "RemoteTypeDropboxDescription",
                RequiresSignIn = true
            },

            new RemoteTypeDefinition
            {
                Type = "box",
                LabelKey = "RemoteTypeBox",
                DescriptionKey = "RemoteTypeBoxDescription",
                RequiresSignIn = true
            },

            new RemoteTypeDefinition
            {
                Type = "pcloud",
                LabelKey = "RemoteTypePcloud",
                DescriptionKey = "RemoteTypePcloudDescription",
                RequiresSignIn = true
            },

            new RemoteTypeDefinition
            {
                Type = "mega",
                LabelKey = "RemoteTypeMega",
                DescriptionKey = "RemoteTypeMegaDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "user", LabelKey = "FieldEmail", Required = true },
                    new RemoteFieldDefinition
                    {
                        Key = "pass", LabelKey = "FieldPassword",
                        Kind = RemoteFieldKind.Password, Required = true
                    }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "crypt",
                LabelKey = "RemoteTypeCrypt",
                DescriptionKey = "RemoteTypeCryptDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "remote", LabelKey = "FieldStoreInside",
                        Kind = RemoteFieldKind.Remote, Required = true
                    },
                    new RemoteFieldDefinition
                    {
                        Key = PathFieldKey, LabelKey = "FieldFolder",
                        Kind = RemoteFieldKind.Text, DefaultValue = "Encrypted"
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "password", LabelKey = "FieldPassword",
                        Kind = RemoteFieldKind.Password, Required = true, CanGenerate = true,
                        HintKey = "FieldPasswordHint"
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "password2", LabelKey = "FieldSalt",
                        Kind = RemoteFieldKind.Password, CanGenerate = true,
                        HintKey = "FieldSaltHint"
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "filename_encryption", LabelKey = "FieldFilenameEncryption",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "standard",
                        Choices = new[] { "standard", "obfuscate", "off" },
                        ChoiceLabelKeys = new[] { "FilenameEncStandard", "FilenameEncObfuscate", "FilenameEncOff" }
                    }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "combine",
                LabelKey = "RemoteTypeCombine",
                DescriptionKey = "RemoteTypeCombineDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "upstreams", LabelKey = "FieldIncludeRemotes",
                        Kind = RemoteFieldKind.RemoteList, Required = true
                    }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "alias",
                LabelKey = "RemoteTypeAlias",
                DescriptionKey = "RemoteTypeAliasDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "remote", LabelKey = "FieldPointsAt",
                        Kind = RemoteFieldKind.Remote, Required = true
                    },
                    new RemoteFieldDefinition
                    {
                        Key = PathFieldKey, LabelKey = "FieldFolder", Kind = RemoteFieldKind.Text
                    }
                }
            },




            new RemoteTypeDefinition
            {
                Type = "sftp",
                LabelKey = "RemoteTypeSftp",
                DescriptionKey = "RemoteTypeSftpDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "host", LabelKey = "FieldHost", Required = true },
                    new RemoteFieldDefinition { Key = "user", LabelKey = "FieldUser", Required = true },
                    new RemoteFieldDefinition { Key = "port", LabelKey = "FieldPort", DefaultValue = "22" },
                    new RemoteFieldDefinition
                    {
                        Key = "pass", LabelKey = "FieldPassword", Kind = RemoteFieldKind.Password,
                        HintKey = "FieldSftpPasswordHint"
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "key_file", LabelKey = "FieldKeyFile", HintKey = "FieldKeyFileHint"
                    }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "webdav",
                LabelKey = "RemoteTypeWebdav",
                DescriptionKey = "RemoteTypeWebdavDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "url", LabelKey = "FieldUrl", Required = true },
                    new RemoteFieldDefinition
                    {
                        Key = "vendor", LabelKey = "FieldVendor",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "nextcloud",
                        Choices = new[] { "nextcloud", "owncloud", "sharepoint", "other" },
                        ChoiceLabelKeys = new[] { "VendorNextcloud", "VendorOwncloud", "VendorSharepoint", "VendorOther" }
                    },
                    new RemoteFieldDefinition { Key = "user", LabelKey = "FieldUser" },
                    new RemoteFieldDefinition { Key = "pass", LabelKey = "FieldPassword", Kind = RemoteFieldKind.Password }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "ftp",
                LabelKey = "RemoteTypeFtp",
                DescriptionKey = "RemoteTypeFtpDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "host", LabelKey = "FieldHost", Required = true },
                    new RemoteFieldDefinition { Key = "user", LabelKey = "FieldUser" },
                    new RemoteFieldDefinition { Key = "port", LabelKey = "FieldPort", DefaultValue = "21" },
                    new RemoteFieldDefinition { Key = "pass", LabelKey = "FieldPassword", Kind = RemoteFieldKind.Password }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "b2",
                LabelKey = "RemoteTypeB2",
                DescriptionKey = "RemoteTypeB2Description",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "account", LabelKey = "FieldB2KeyId", Required = true },
                    new RemoteFieldDefinition
                    {
                        Key = "key", LabelKey = "FieldB2Key",
                        Kind = RemoteFieldKind.Password, Required = true
                    }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "opendrive",
                LabelKey = "RemoteTypeOpenDrive",
                DescriptionKey = "RemoteTypeOpenDriveDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "username", LabelKey = "FieldUser", Required = true },
                    new RemoteFieldDefinition
                    {
                        Key = "password", LabelKey = "FieldPassword",
                        Kind = RemoteFieldKind.Password, Required = true
                    }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "smb",
                LabelKey = "RemoteTypeSmb",
                DescriptionKey = "RemoteTypeSmbDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "host", LabelKey = "FieldHost", Required = true },
                    new RemoteFieldDefinition { Key = "user", LabelKey = "FieldUser" },
                    new RemoteFieldDefinition { Key = "pass", LabelKey = "FieldPassword", Kind = RemoteFieldKind.Password }
                }
            }
        };
    }
}
