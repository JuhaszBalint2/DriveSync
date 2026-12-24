using System.Collections.Generic;
using System.Linq;
using DriveSync.WPF.Localization;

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
        Choice,

        /// <summary>Picks a folder on this computer, through the Windows folder picker.</summary>
        FolderPath
    }

    public class RemoteFieldDefinition
    {
        /// <summary>
        /// The rclone config key. Keys beginning with two underscores are composed into
        /// another key by the dialog rather than written out on their own.
        /// </summary>
        public string Key { get; set; } = string.Empty;

        public string LabelKey { get; set; } = string.Empty;

        /// <summary>
        /// Wording used as it is, for fields built from rclone's own description, which has
        /// no translation keys. Used only when there is no <see cref="LabelKey"/>.
        /// </summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>Hint used as it is, when there is no <see cref="HintKey"/>.</summary>
        public string Hint { get; set; } = string.Empty;

        /// <summary>Choice wording used as it is, when there are no choice keys.</summary>
        public string[] ChoiceLabels { get; set; } = System.Array.Empty<string>();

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

        /// <summary>
        /// For <see cref="RemoteFieldKind.RemoteList"/>: the locations are written as "remote:"
        /// entries, as a union takes them, rather than "folder=remote:" as a combined one does.
        /// </summary>
        public bool PlainRemoteList { get; set; }
    }

    public class RemoteTypeDefinition
    {
        /// <summary>The rclone backend name, e.g. "crypt".</summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>
        /// What this application calls the entry, where that differs from the backend name.
        ///
        /// A folder on this computer and a shortcut to another location are the same rclone
        /// backend underneath, and they are two entirely different things to the person
        /// choosing one. The key tells the forms apart where the backend name cannot.
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>The key if it has one, otherwise the backend name.</summary>
        public string Id => string.IsNullOrEmpty(Key) ? Type : Key;

        public string LabelKey { get; set; } = string.Empty;
        public string DescriptionKey { get; set; } = string.Empty;

        /// <summary>Wording used as it is, for a form built from rclone's description.</summary>
        public string Label { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        public RemoteFieldDefinition[] Fields { get; set; } = System.Array.Empty<RemoteFieldDefinition>();

        /// <summary>
        /// True when the provider authenticates in a browser. The dialog runs the sign in
        /// and stores the resulting token, so the user picks the account they want and
        /// nothing else is asked of them.
        /// </summary>
        public bool RequiresSignIn { get; set; }

        /// <summary>
        /// True for a kind built from rclone's description whose settings have the shape of one
        /// that signs in through a browser: a token, and an application registration to get it
        /// with. Such a kind is offered the sign in rather than put through it, because the shape
        /// alone does not prove it: one or two providers keep a token but are given a user name
        /// and a password instead. The choice is a tick box, and both ways work.
        /// </summary>
        public bool OffersSignIn { get; set; }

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
        /// <summary>
        /// Whether this location is a folder on this computer rather than a shortcut to
        /// another location. Both are stored as an alias; what tells them apart is whether
        /// the thing it points at is a path on a disk or the name of another location.
        /// </summary>
        public static bool IsLocalFolder(string type, IReadOnlyDictionary<string, string> config)
        {
            if (!string.Equals(type, "alias", System.StringComparison.OrdinalIgnoreCase) ||
                config == null ||
                !config.TryGetValue("remote", out var target) ||
                string.IsNullOrWhiteSpace(target))
            {
                return false;
            }

            // "C:\..." or "\\server\share", as against "OneDrive:Photos".
            return (target.Length > 2 && target[1] == ':' && (target[2] == '\\' || target[2] == '/'))
                   || target.StartsWith("\\\\", System.StringComparison.Ordinal);
        }

        /// <summary>Kinds of storage that have nothing to set, so no form is offered.</summary>
        private static readonly HashSet<string> NothingToSet =
            new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { "local", "memory" };

        /// <summary>
        /// Whether a location of this kind can be edited here: with a form of this
        /// application's own, or else with one built from rclone's description.
        /// </summary>
        public static bool CanEdit(string type) =>
            !string.IsNullOrWhiteSpace(type) && !NothingToSet.Contains(type);

        /// <summary>
        /// A form for a kind of storage this application has no form of its own for, built
        /// from rclone's description of it.
        ///
        /// It shows the settings rclone lists as the ordinary ones, and any other setting that
        /// already holds a value, so nothing stored is hidden. A password starts empty and an
        /// empty one is left as it was. Nothing is prefilled with rclone's default, and a
        /// choice starts on "default" unless a value is stored, so opening the form and
        /// saving it writes nothing that was not already there. The wording is rclone's, and
        /// so English: rclone is not translated.
        /// </summary>
        public static RemoteTypeDefinition FromBackend(
            string type,
            IReadOnlyList<Infrastructure.Services.BackendOption> options,
            IReadOnlyDictionary<string, string> stored,
            string? description = null)
        {
            var fields = new List<RemoteFieldDefinition>();

            // Read before the settings are filtered: the token itself is never typed, so it is
            // about to be left out of the form, and it is what says a browser is involved.
            var names = new HashSet<string>(
                options.Select(o => o.Name), System.StringComparer.OrdinalIgnoreCase);

            var signsIn = names.Contains("token") &&
                          names.Contains("client_id") &&
                          names.Contains("client_secret");

            foreach (var option in options)
            {
                var hasValue = stored != null && stored.ContainsKey(option.Name);

                if (option.Name == "token" || option.Name.StartsWith("config_", System.StringComparison.Ordinal))
                {
                    // Managed by signing in, never typed.
                    continue;
                }

                if (!hasValue && (option.Advanced || option.Hidden))
                {
                    continue;
                }

                var help = FirstSentence(option.Help);
                var hint = help;
                if (!string.IsNullOrEmpty(option.DefaultText) && !option.IsPassword)
                {
                    hint = Join(hint, string.Format(
                        LocalizationManager.Instance["BackendDefaultHint"], option.DefaultText));
                }

                var field = new RemoteFieldDefinition
                {
                    Key = option.Name,
                    Label = Humanise(option.Name),
                    // Required only where rclone says so and there is nothing stored: an empty
                    // password when editing means "keep the one there is".
                    Required = option.Required && !hasValue
                };

                if (option.IsPassword || (option.Sensitive && LooksSecret(option.Name)))
                {
                    field.Kind = RemoteFieldKind.Password;
                    field.Hint = help;
                }
                else if (string.Equals(option.Type, "bool", System.StringComparison.OrdinalIgnoreCase))
                {
                    field.Kind = RemoteFieldKind.Choice;
                    field.Choices = new[] { string.Empty, "true", "false" };
                    field.ChoiceLabels = new[]
                    {
                        DefaultChoice(option.DefaultText),
                        LocalizationManager.Instance["Yes"],
                        LocalizationManager.Instance["No"]
                    };
                    field.Hint = help;
                }
                else if (option.Exclusive && option.Examples.Count > 0)
                {
                    field.Kind = RemoteFieldKind.Choice;
                    field.Choices = new[] { string.Empty }
                        .Concat(option.Examples.Select(e => e.Key)).ToArray();
                    field.ChoiceLabels = new[] { DefaultChoice(option.DefaultText) }
                        .Concat(option.Examples.Select(e =>
                            string.IsNullOrWhiteSpace(e.Value) ? e.Key : e.Key + " - " + FirstSentence(e.Value)))
                        .ToArray();
                    field.Hint = help;
                }
                else
                {
                    field.Kind = RemoteFieldKind.Text;
                    if (option.Examples.Count > 0)
                    {
                        hint = Join(hint, string.Format(
                            LocalizationManager.Instance["BackendExamplesHint"],
                            string.Join(", ", option.Examples.Select(e => e.Key).Where(k => k.Length > 0).Take(4))));
                    }
                    field.Hint = hint;
                }

                fields.Add(field);
            }

            return new RemoteTypeDefinition
            {
                Type = type,
                Key = "backend:" + type,

                // rclone's own description where there is one, which reads as the name of the
                // service rather than of its backend: "Microsoft Azure Blob Storage", not
                // "azureblob". Its own name is kept alongside, since that is what a user who
                // looked the storage up in rclone's documentation will be looking for.
                Label = string.IsNullOrWhiteSpace(description)
                    ? string.Format(LocalizationManager.Instance["RemoteTypeGeneric"], type)
                    : $"{FirstSentence(description)} ({type})",
                Description = LocalizationManager.Instance["RemoteTypeGenericDescription"],
                OffersSignIn = signsIn,
                Fields = fields.ToArray()
            };
        }

        /// <summary>
        /// Whether a setting rclone calls sensitive is also secret. rclone uses "sensitive"
        /// for anything it keeps out of logs, which includes server addresses and user names;
        /// hiding those behind dots would only stop people seeing their own settings.
        /// </summary>
        private static bool LooksSecret(string name)
        {
            var lower = (name ?? string.Empty).ToLowerInvariant();
            return lower.Contains("key") || lower.Contains("secret") ||
                   lower.Contains("token") || lower.Contains("pass");
        }

        private static string DefaultChoice(string defaultText) =>
            string.IsNullOrEmpty(defaultText)
                ? LocalizationManager.Instance["BackendDefaultChoiceEmpty"]
                : string.Format(LocalizationManager.Instance["BackendDefaultChoice"], defaultText);

        private static string FirstSentence(string text)
        {
            var line = (text ?? string.Empty).Split('\n').FirstOrDefault()?.Trim() ?? string.Empty;
            return line.Length > 160 ? line.Substring(0, 157) + "..." : line;
        }

        private static string Join(string first, string second) =>
            string.IsNullOrEmpty(first) ? second : first + " " + second;

        /// <summary>"access_key_id" reads as "Access key id".</summary>
        private static string Humanise(string name)
        {
            var words = (name ?? string.Empty).Replace('_', ' ').Trim();
            return words.Length == 0 ? name ?? string.Empty : char.ToUpperInvariant(words[0]) + words.Substring(1);
        }

        /// <summary>Which form edits this location.</summary>
        public static string KeyFor(string type, IReadOnlyDictionary<string, string> config) =>
            IsLocalFolder(type, config) ? "localfolder" : type;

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
                // Several locations seen as one, their folders merged: drives pooled together, or a
                // cloud account and a disk read as one. New files go where the policy says.
                Type = "union",
                LabelKey = "RemoteTypeUnion",
                DescriptionKey = "RemoteTypeUnionDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "upstreams", LabelKey = "FieldUnionMembers",
                        Kind = RemoteFieldKind.RemoteList, Required = true, PlainRemoteList = true
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "create_policy", LabelKey = "FieldUnionCreate",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "epmfs",
                        Choices = new[] { "epmfs", "mfs", "ff", "lus" },
                        ChoiceLabelKeys = new[] { "UnionCreateExisting", "UnionCreateMostFree", "UnionCreateFirst", "UnionCreateLeastUsed" }
                    }
                }
            },

            new RemoteTypeDefinition
            {
                // Files kept compressed in another location, and read back as they were.
                Type = "compress",
                LabelKey = "RemoteTypeCompress",
                DescriptionKey = "RemoteTypeCompressDescription",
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
                        Kind = RemoteFieldKind.Text, DefaultValue = "Compressed"
                    },
                    // Always written: a location saved without a level stored files uncompressed
                    // with rclone 1.76, whatever its help says the default is.
                    new RemoteFieldDefinition
                    {
                        Key = "level", LabelKey = "FieldCompressLevel",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "-1",
                        Choices = new[] { "-1", "9", "1" },
                        ChoiceLabelKeys = new[] { "CompressLevelDefault", "CompressLevelBest", "CompressLevelFast" }
                    }
                }
            },

            new RemoteTypeDefinition
            {
                // Large files kept in pieces in another location, for a provider with a limit on
                // the size of one file, and read back whole.
                Type = "chunker",
                LabelKey = "RemoteTypeChunker",
                DescriptionKey = "RemoteTypeChunkerDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "remote", LabelKey = "FieldStoreInside",
                        Kind = RemoteFieldKind.Remote, Required = true
                    },
                    new RemoteFieldDefinition
                    {
                        Key = PathFieldKey, LabelKey = "FieldFolder", Kind = RemoteFieldKind.Text
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "chunk_size", LabelKey = "FieldChunkSize",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "2G",
                        Choices = new[] { "100M", "500M", "1G", "2G", "4G" },
                        ChoiceLabelKeys = new[] { "ChunkSize100M", "ChunkSize500M", "ChunkSize1G", "ChunkSize2G", "ChunkSize4G" }
                    }
                }
            },

            new RemoteTypeDefinition
            {
                // Another location, with the checksums of its files remembered here, for one that
                // keeps none of its own: checks and comparisons then need not read the files again.
                Type = "hasher",
                LabelKey = "RemoteTypeHasher",
                DescriptionKey = "RemoteTypeHasherDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "remote", LabelKey = "FieldStoreInside",
                        Kind = RemoteFieldKind.Remote, Required = true
                    },
                    new RemoteFieldDefinition
                    {
                        Key = PathFieldKey, LabelKey = "FieldFolder", Kind = RemoteFieldKind.Text
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "hashes", LabelKey = "FieldHasherKinds",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "md5,sha1",
                        Choices = new[] { "md5,sha1", "sha256", "md5", "sha1" },
                        ChoiceLabelKeys = new[] { "HasherMd5Sha1", "HasherSha256", "HasherMd5", "HasherSha1" }
                    },
                    new RemoteFieldDefinition
                    {
                        Key = "max_age", LabelKey = "FieldHasherKeep",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "off",
                        Choices = new[] { "off", "30d", "7d", "0" },
                        ChoiceLabelKeys = new[] { "HasherKeepForever", "HasherKeep30", "HasherKeep7", "HasherKeepNever" }
                    }
                }
            },

            new RemoteTypeDefinition
            {
                // A folder on this computer is an rclone "alias" pointing at a path rather
                // than at another location. rclone has a backend for the local disk as a
                // whole, but it holds no path of its own, so it cannot stand for "my
                // Documents folder" the way a location in this application has to.
                Key = "localfolder",
                Type = "alias",
                LabelKey = "RemoteTypeLocalFolder",
                DescriptionKey = "RemoteTypeLocalFolderDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "remote", LabelKey = "FieldFolderOnThisPc",
                        Kind = RemoteFieldKind.FolderPath, Required = true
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
                // Object storage with keys rather than a sign in. S3 is spoken by far more
                // than Amazon, so the provider is asked for; only it decides the defaults
                // rclone applies, and an endpoint is only needed for providers without one.
                Type = "s3",
                LabelKey = "RemoteTypeS3",
                DescriptionKey = "RemoteTypeS3Description",
                Fields = new[]
                {
                    new RemoteFieldDefinition
                    {
                        Key = "provider", LabelKey = "FieldS3Provider",
                        Kind = RemoteFieldKind.Choice, DefaultValue = "AWS",
                        Choices = new[] { "AWS", "Cloudflare", "Wasabi", "Minio", "DigitalOcean", "Other" },
                        ChoiceLabelKeys = new[]
                        {
                            "S3ProviderAws", "S3ProviderCloudflare", "S3ProviderWasabi",
                            "S3ProviderMinio", "S3ProviderDigitalOcean", "S3ProviderOther"
                        }
                    },
                    new RemoteFieldDefinition { Key = "access_key_id", LabelKey = "FieldAccessKeyId", Required = true },
                    new RemoteFieldDefinition
                    {
                        Key = "secret_access_key", LabelKey = "FieldSecretAccessKey",
                        Kind = RemoteFieldKind.Password, Required = true
                    },
                    new RemoteFieldDefinition { Key = "region", LabelKey = "FieldRegion", HintKey = "FieldRegionHint" },
                    new RemoteFieldDefinition { Key = "endpoint", LabelKey = "FieldEndpoint", HintKey = "FieldEndpointHint" }
                }
            },

            new RemoteTypeDefinition
            {
                Type = "azureblob",
                LabelKey = "RemoteTypeAzureBlob",
                DescriptionKey = "RemoteTypeAzureBlobDescription",
                Fields = new[]
                {
                    new RemoteFieldDefinition { Key = "account", LabelKey = "FieldStorageAccount", Required = true },
                    new RemoteFieldDefinition
                    {
                        Key = "key", LabelKey = "FieldAccountKey",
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
