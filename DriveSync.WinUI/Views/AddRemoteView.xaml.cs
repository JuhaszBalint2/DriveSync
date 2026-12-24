// Ported from the WPF app's AddRemoteDialog: the same forms, checks and sign in.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

namespace DriveSync.WinUI.Views
{
    /// <summary>
    /// Creates an rclone remote from a form. The whole point is that a user never has to
    /// open a terminal: the form is generated from <see cref="RemoteDefinitions"/> and the
    /// values are handed to rclone, which obscures any passwords on the way into its config.
    /// </summary>
    public sealed partial class AddRemoteView : UserControl, INotifyPropertyChanged
    {
        private readonly IRcloneService _rcloneService;
        private readonly string[] _existingRemotes;
        private readonly Dictionary<string, FrameworkElement> _inputs = new Dictionary<string, FrameworkElement>();

        private readonly string? _editingRemote;
        private Dictionary<string, string> _existingSettings = new Dictionary<string, string>();

        private TextBox? _nameBox;
        private CheckBox? _signInBox;
        private string? _errorMessage;
        private string _statusMessage = string.Empty;

        /// <summary>
        /// A kind of storage offered in the list but not yet described. rclone's description of
        /// every kind it supports runs to about a megabyte, so a form is built from it only when
        /// someone actually picks that kind.
        /// </summary>
        private sealed class PendingKind
        {
            public PendingKind(BackendKind kind)
            {
                Kind = kind;
            }

            public BackendKind Kind { get; }

            public RemoteTypeDefinition? Built { get; set; }
        }

        /// <param name="editingRemote">Name of the remote being changed, or null to add one.</param>
        /// <param name="editingType">Backend type of the remote being changed.</param>
        public ModalWindow? Host { get; set; }

        /// <summary>What the window is called: adding a location, or changing one.</summary>
        public string WindowTitle { get; private set; } = LocalizationManager.Instance["AddRemoteTitle"];

        public AddRemoteView(
            IRcloneService rcloneService,
            IEnumerable<string> existingRemotes,
            string? editingRemote = null,
            string? editingType = null,
            string? editingKey = null,
            RemoteTypeDefinition? builtDefinition = null)
        {
            InitializeComponent();

            _rcloneService = rcloneService;
            _existingRemotes = existingRemotes.ToArray();
            _editingRemote = editingRemote;

            // A form built from rclone's description stands alone: it is the only one that
            // fits a kind of storage this application has no form of its own for.
            var offered = builtDefinition != null
                ? new[] { builtDefinition }
                : RemoteDefinitions.All;

            if (builtDefinition != null)
            {
                editingKey = builtDefinition.Id;
            }

            foreach (var definition in offered)
            {
                // When changing a location, only the form that belongs to it makes sense.
                // Matched on the key rather than the backend name, because a folder on this
                // computer and a shortcut to another location share a backend and would
                // otherwise offer each other's form.
                var wanted = editingKey ?? editingType;

                if (_editingRemote != null && !string.Equals(definition.Id, wanted, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                TypeCombo.Items.Add(new ComboBoxItem
                {
                    Content = LabelOf(definition),
                    Tag = definition
                });
            }

            TypeCombo.SelectedIndex = 0;

            if (_editingRemote != null)
            {
                WindowTitle = LocalizationManager.Instance["EditRemoteTitle"];
                HeadingText.Text = WindowTitle;
                TypeCombo.IsEnabled = false;
                CreateButton.Content = LocalizationManager.Instance["SaveChanges"];
                Loaded += async (_, _) => await LoadExistingAsync();
            }
            else if (builtDefinition == null)
            {
                // The kinds with wording of this application's own are above; everything else
                // rclone can reach is added below them once rclone has been asked.
                Loaded += async (_, _) => await AddEveryOtherKindAsync();
            }
        }

        /// <summary>
        /// Adds every other kind of storage rclone supports to the list.
        ///
        /// The seventeen kinds above these have wording, a suggested name and, where a browser is
        /// involved, a sign in this application has tried itself. The rest are described by rclone
        /// alone, which is enough to make a form from, and far better than telling someone their
        /// storage cannot be added here when rclone has supported it for years.
        /// </summary>
        private async Task AddEveryOtherKindAsync()
        {
            IReadOnlyList<BackendKind> kinds;

            try
            {
                kinds = await _rcloneService.ListBackends(CancellationToken.None);
            }
            catch (Exception)
            {
                // Silent on purpose: the list still holds every kind that was there before, and
                // nothing the user was about to do has failed.
                return;
            }

            var alreadyOffered = new HashSet<string>(
                RemoteDefinitions.All.Select(d => d.Type), StringComparer.OrdinalIgnoreCase);

            var others = kinds
                .Where(k => !k.Hidden &&
                            !alreadyOffered.Contains(k.Name) &&
                            RemoteDefinitions.CanEdit(k.Name))
                .OrderBy(k => Describe(k), StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            if (others.Count == 0)
            {
                return;
            }

            // A heading rather than a separator, so it is clear what the second group is. It
            // cannot be chosen, which is what keeps it a heading.
            TypeCombo.Items.Add(new ComboBoxItem
            {
                Content = LocalizationManager.Instance["MoreStorageKinds"],
                IsEnabled = false,
                FontWeight = FontWeights.SemiBold
            });

            foreach (var kind in others)
            {
                TypeCombo.Items.Add(new ComboBoxItem
                {
                    Content = Describe(kind),
                    Tag = new PendingKind(kind)
                });
            }
        }

        /// <summary>
        /// How a kind reads in the list: the service's name as rclone gives it, with rclone's own
        /// name for it alongside, since that is what someone following rclone's documentation
        /// will be looking for.
        /// </summary>
        private static string Describe(BackendKind kind)
        {
            var description = (kind.Description ?? string.Empty).Split(',')[0].Trim();

            return string.IsNullOrEmpty(description) || string.Equals(
                       description, kind.Name, StringComparison.OrdinalIgnoreCase)
                ? kind.Name
                : $"{description} ({kind.Name})";
        }

        private static string LabelOf(RemoteTypeDefinition definition) =>
            string.IsNullOrEmpty(definition.LabelKey)
                ? definition.Label
                : LocalizationManager.Instance[definition.LabelKey];

        private static string LabelOf(RemoteFieldDefinition field) =>
            string.IsNullOrEmpty(field.LabelKey)
                ? field.Label
                : LocalizationManager.Instance[field.LabelKey];

        /// <summary>Pre-fills the form with what the remote is set to today.</summary>
        private async Task LoadExistingAsync()
        {
            var read = false;
            try
            {
                _existingSettings = await _rcloneService.GetRemoteConfig(_editingRemote!, CancellationToken.None);
                read = true;

                // The folder inside the location this one wraps, "Encrypted" in "Gdrive:Encrypted",
                // shown in its own box. The box used to start on the default folder instead, and
                // saving without touching it pointed the location somewhere else.
                if (_existingSettings.TryGetValue("remote", out var wrapped) &&
                    !RemoteDefinitions.IsLocalFolder("alias", _existingSettings))
                {
                    var colon = (wrapped ?? string.Empty).IndexOf(':');
                    _existingSettings[RemoteDefinitions.PathFieldKey] = colon >= 0
                        ? wrapped!.Substring(colon + 1).Trim('/')
                        : string.Empty;
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = ex.Message.Split('\n')[0].Trim();
            }

            BuildForm();

            // Not saved over settings that could not be read: the form would hold defaults, and
            // saving them would change what the location is, how an encrypted one scrambles its
            // names among them, without anyone having touched it.
            if (!read)
            {
                CreateButton.IsEnabled = false;
            }
        }

        /// <summary>Name of the remote once it has been created.</summary>
        public string CreatedRemoteName { get; private set; } = string.Empty;

        public string? ErrorMessage
        {
            get => _errorMessage;
            private set { _errorMessage = value; OnPropertyChanged(); }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set { _statusMessage = value; OnPropertyChanged(); }
        }

        private RemoteTypeDefinition? SelectedType
        {
            get
            {
                var tag = (TypeCombo.SelectedItem as ComboBoxItem)?.Tag;

                return tag switch
                {
                    RemoteTypeDefinition definition => definition,
                    PendingKind pending => pending.Built,
                    _ => null
                };
            }
        }

        private async void TypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                // A kind described by rclone alone is described when it is chosen, not before.
                if ((TypeCombo.SelectedItem as ComboBoxItem)?.Tag is PendingKind pending &&
                    pending.Built == null)
                {
                    await DescribeAsync(pending);
                }

                BuildForm();
            }
            catch (Exception ex)
            {
                // Nobody is waiting on this, so anything let out would end the application.
                ErrorMessage = ex.Message.Split('\n')[0].Trim();
            }
        }

        /// <summary>
        /// Asks rclone what one kind of storage needs, and makes a form of it. rclone is asked
        /// once for all kinds and the answer is kept, so this waits only the first time.
        /// </summary>
        private async Task DescribeAsync(PendingKind pending)
        {
            FieldsPanel.Children.Clear();
            _inputs.Clear();
            ErrorMessage = null;
            StatusMessage = string.Format(
                LocalizationManager.Instance["ReadingStorageKind"], pending.Kind.Name);

            try
            {
                var options = await _rcloneService.GetBackendOptions(
                    pending.Kind.Name, CancellationToken.None);

                if (options == null)
                {
                    ErrorMessage = string.Format(
                        LocalizationManager.Instance["StorageKindUnknown"], pending.Kind.Name);
                    return;
                }

                pending.Built = RemoteDefinitions.FromBackend(
                    pending.Kind.Name,
                    options,
                    new Dictionary<string, string>(),
                    pending.Kind.Description);
            }
            finally
            {
                StatusMessage = string.Empty;
            }
        }

        /// <summary>Regenerates the form for the selected backend.</summary>
        private void BuildForm()
        {
            if (FieldsPanel == null)
            {
                return;
            }

            ErrorMessage = null;
            FieldsPanel.Children.Clear();
            _inputs.Clear();

            var definition = SelectedType;
            if (definition == null)
            {
                return;
            }

            DescriptionText.Text = string.IsNullOrEmpty(definition.DescriptionKey)
                ? definition.Description
                : LocalizationManager.Instance[definition.DescriptionKey];

            // Every remote needs a name, whatever its type. Renaming in place is not
            // something rclone supports, so the name is fixed while editing.
            _nameBox = new TextBox { VerticalContentAlignment = VerticalAlignment.Center };
            _nameBox.Text = _editingRemote ?? SuggestName(definition.Type);
            _nameBox.IsEnabled = _editingRemote == null;
            FieldsPanel.Children.Add(BuildRow(
                LocalizationManager.Instance["FieldRemoteName"], _nameBox, string.Empty));

            _signInBox = null;

            if (definition.RequiresSignIn)
            {
                FieldsPanel.Children.Add(new TextBlock
                {
                    Text = LocalizationManager.Instance["SignInExplain"],
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                });
                return;
            }

            // A kind whose settings look like one that signs in through a browser is offered the
            // sign in rather than put through it: the settings alone do not prove it, and one or
            // two providers keep a token but are given a user name and a password instead. Both
            // ways are here, and the usual one is ticked.
            if (definition.OffersSignIn && _editingRemote == null)
            {
                _signInBox = new CheckBox
                {
                    Content = LocalizationManager.Instance["SignInWithBrowser"],
                    IsChecked = true,
                    Margin = new Thickness(0, 4, 0, 2)
                };

                FieldsPanel.Children.Add(_signInBox);
                FieldsPanel.Children.Add(new TextBlock
                {
                    Text = LocalizationManager.Instance["SignInWithBrowserHint"],
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 0, 10),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                });
            }

            foreach (var field in definition.Fields)
            {
                var input = CreateInput(field);
                _inputs[field.Key] = input;

                var hint = string.IsNullOrEmpty(field.HintKey)
                    ? field.Hint
                    : LocalizationManager.Instance[field.HintKey];

                FieldsPanel.Children.Add(BuildRow(LabelOf(field), input, hint, field));
            }
        }

        private FrameworkElement CreateInput(RemoteFieldDefinition field)
        {
            switch (field.Kind)
            {
                case RemoteFieldKind.Password:
                    return new PasswordBox { VerticalContentAlignment = VerticalAlignment.Center };

                case RemoteFieldKind.Remote:
                {
                    var combo = new ComboBox { VerticalContentAlignment = VerticalAlignment.Center };
                    foreach (var remote in _existingRemotes)
                    {
                        combo.Items.Add(remote);
                    }

                    // When editing, start on the location this one actually uses. Falling to
                    // the first entry instead would quietly repoint it somewhere else the
                    // moment the user pressed Save without touching this field.
                    var storedName = StoredValue(field.Key).Split(':')[0];
                    var storedRemote = _existingRemotes.FirstOrDefault(
                        r => string.Equals(r, storedName, StringComparison.OrdinalIgnoreCase));

                    if (storedRemote != null)
                    {
                        combo.SelectedItem = storedRemote;
                    }
                    else if (combo.Items.Count > 0 && _editingRemote == null)
                    {
                        // Only for a new location. One being changed whose location underneath has
                        // gone is left with nothing chosen, so it is chosen on purpose rather than
                        // pointed at whatever happens to be first in the list.
                        combo.SelectedIndex = 0;
                    }

                    return combo;
                }

                case RemoteFieldKind.RemoteList:
                {
                    // Ticked to match what this location already includes, so the form shows
                    // the current arrangement instead of an empty list the user would have
                    // to rebuild from memory.
                    var included = StoredValue(field.Key);
                    var panel = new StackPanel();

                    foreach (var remote in _existingRemotes)
                    {
                        panel.Children.Add(new CheckBox
                        {
                            Content = remote,
                            Tag = remote,
                            FontSize = 12,
                            Margin = new Thickness(0, 2, 0, 2),
                            IsChecked = UpstreamsInclude(included, remote)
                        });
                    }

                    return panel;
                }

                case RemoteFieldKind.FolderPath:
                {
                    // The path is shown, and picked with the Windows folder picker rather
                    // than typed: this application is for people who should never have to
                    // know how a path is spelled.
                    var grid = new Grid();
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var path = new TextBox
                    {
                        VerticalContentAlignment = VerticalAlignment.Center,
                        Text = StoredValue(field.Key)
                    };

                    var browse = new Button
                    {
                        Content = LocalizationManager.Instance["BrowseThisPc"],
                        Padding = new Thickness(14, 0, 14, 0),
                        Margin = new Thickness(8, 0, 0, 0),
                    };

                    browse.Click += async (_, _) =>
                    {
                        var picker = new OpenFolderDialog
                        {
                            Title = LocalizationManager.Instance["BrowseThisPcTitle"],
                            Owner = Host
                        };

                        if (!string.IsNullOrWhiteSpace(path.Text) && Directory.Exists(path.Text))
                        {
                            picker.InitialDirectory = path.Text;
                        }

                        if (await picker.ShowDialogAsync() == true)
                        {
                            path.Text = picker.FolderName;
                        }
                    };

                    Grid.SetColumn(browse, 1);
                    grid.Children.Add(path);
                    grid.Children.Add(browse);

                    return grid;
                }

                case RemoteFieldKind.Choice:
                {
                    var combo = new ComboBox { VerticalContentAlignment = VerticalAlignment.Center };
                    for (var i = 0; i < field.Choices.Length; i++)
                    {
                        var label = i < field.ChoiceLabelKeys.Length
                            ? LocalizationManager.Instance[field.ChoiceLabelKeys[i]]
                            : i < field.ChoiceLabels.Length
                                ? field.ChoiceLabels[i]
                                : field.Choices[i];
                        combo.Items.Add(new ComboBoxItem { Content = label, Tag = field.Choices[i] });
                    }

                    // The stored answer wins over the default. Without this, opening the
                    // form and saving it changed settings nobody touched, and for an
                    // encrypted location that includes how file names are scrambled.
                    var stored = StoredValue(field.Key);
                    var storedIndex = Array.IndexOf(field.Choices, stored);
                    var defaultIndex = Array.IndexOf(field.Choices, field.DefaultValue);

                    combo.SelectedIndex = storedIndex >= 0
                        ? storedIndex
                        : defaultIndex >= 0 ? defaultIndex : 0;

                    return combo;
                }

                default:
                    return new TextBox
                    {
                        VerticalContentAlignment = VerticalAlignment.Center,
                        // Existing value when editing; passwords are never read back, since
                        // rclone stores them obscured and showing that would be meaningless.
                        Text = _existingSettings.TryGetValue(field.Key, out var current)
                            ? current
                            : field.DefaultValue
                    };
            }
        }

        /// <summary>What this location has stored for a setting, empty when adding a new one.</summary>
        private string StoredValue(string key) =>
            _existingSettings.TryGetValue(key, out var value) ? value ?? string.Empty : string.Empty;

        /// <summary>
        /// Splits a list of upstreams into its entries, each of the form "folder=remote:".
        /// An entry may be quoted when either side contains a space.
        /// </summary>
        private static IEnumerable<string> SplitUpstreams(string upstreams) =>
            CombineMembers.Split(upstreams);

        /// <summary>The location an entry points at, with its folder label and path removed.</summary>
        private static string UpstreamTarget(string entry) =>
            CombineMembers.TargetOf(entry);

        /// <summary>
        /// Whether this location is one of the upstreams. The comparison is against the
        /// right hand side of each entry, because the left hand side is the folder label
        /// the user chose, which need not resemble the location's name at all: a network
        /// share named after the machine it runs on is commonly listed as "nas=FileServer:".
        /// </summary>
        private static bool UpstreamsInclude(string upstreams, string remote)
        {
            if (string.IsNullOrEmpty(remote))
            {
                return false;
            }

            return SplitUpstreams(upstreams)
                .Any(entry => string.Equals(UpstreamTarget(entry), remote, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The folder label already in use for a location, or null if it is new.</summary>
        private string? ExistingUpstreamLabel(string remote)
        {
            foreach (var entry in SplitUpstreams(StoredValue("upstreams")))
            {
                if (!string.Equals(UpstreamTarget(entry), remote, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var separator = entry.IndexOf('=');
                if (separator > 0)
                {
                    return entry.Substring(0, separator);
                }
            }

            return null;
        }

        private FrameworkElement BuildRow(
            string label,
            FrameworkElement input,
            string hint,
            RemoteFieldDefinition? field = null)
        {
            var container = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };

            container.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4),
                Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
            });

            // A password field that can be generated gets a button beside it.
            if (field is { CanGenerate: true } && input is PasswordBox passwordBox)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var generate = new Button
                {
                    Content = LocalizationManager.Instance["GeneratePassword"],
                    MinWidth = 92,
                    Margin = new Thickness(7, 0, 0, 0),
                };
                generate.Click += (_, _) => passwordBox.Password = GenerateSecret();

                Grid.SetColumn(generate, 1);
                row.Children.Add(input);
                row.Children.Add(generate);
                container.Children.Add(row);
            }
            else
            {
                container.Children.Add(input);
            }

            if (!string.IsNullOrEmpty(hint))
            {
                container.Children.Add(new TextBlock
                {
                    Text = hint,
                    FontSize = 10.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0),
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                });
            }

            return container;
        }

        /// <summary>A readable, unique default so the user rarely has to invent a name.</summary>
        /// <summary>
        /// The name to start from. It used to be rclone's identifier for the backend with
        /// its first letter capitalised, which produced "Drive" for Google Drive, "Smb" for
        /// a network share and "Onedrive" for OneDrive: the name of the software's plugin
        /// rather than the name of the thing the user is adding.
        /// </summary>
        /// <summary>
        /// Whether rclone will accept this as a name. Its rule is narrower than it looks:
        /// letters and digits, and only "_ - . + @" and space besides, never starting with
        /// a dash or a space nor ending with one. Accented letters are fine. Checking here
        /// means the user is told plainly instead of meeting rclone's own wording after
        /// the attempt fails.
        /// </summary>
        private static bool IsUsableName(string name)
        {
            if (string.IsNullOrEmpty(name) || name[0] == '-' || name[0] == ' ')
            {
                return false;
            }

            if (name[name.Length - 1] == ' ')
            {
                return false;
            }

            foreach (var character in name)
            {
                if (char.IsLetterOrDigit(character))
                {
                    continue;
                }

                if (character != '_' && character != '-' && character != '.' &&
                    character != '+' && character != '@' && character != ' ')
                {
                    return false;
                }
            }

            return true;
        }

        private string SuggestName(string type)
        {
            var baseName = type switch
            {
                "onedrive" => "OneDrive",
                "drive" => "Google Drive",
                "dropbox" => "Dropbox",
                "box" => "Box",
                "pcloud" => "pCloud",
                "mega" => "MEGA",
                "opendrive" => "OpenDrive",
                "b2" => "Backblaze B2",
                "s3" => "S3 storage",
                "azureblob" => "Azure storage",
                "smb" => "Network share",
                "sftp" => "SFTP server",
                "ftp" => "FTP server",
                "webdav" => "WebDAV",
                "crypt" => "Encrypted",
                "combine" => "AllStorage",
                "union" => "Pool",
                "compress" => "Compressed",
                "chunker" => "Chunked",
                "hasher" => "WithChecksums",
                "alias" => "Shortcut",
                _ => char.ToUpperInvariant(type[0]) + type.Substring(1)
            };

            var candidate = baseName;
            var suffix = 2;
            while (_existingRemotes.Contains(candidate, StringComparer.OrdinalIgnoreCase))
            {
                candidate = baseName + suffix;
                suffix++;
            }
            return candidate;
        }

        private static string GenerateSecret()
        {
            // URL-safe so it can be copied anywhere without escaping surprises.
            var bytes = RandomNumberGenerator.GetBytes(24);
            return Convert.ToBase64String(bytes).Replace('+', 'A').Replace('/', 'B').TrimEnd('=');
        }

        private string ReadValue(RemoteFieldDefinition field)
        {
            if (!_inputs.TryGetValue(field.Key, out var input))
            {
                return string.Empty;
            }

            return input switch
            {
                PasswordBox password => password.Password,
                TextBox text => text.Text?.Trim() ?? string.Empty,
                ComboBox combo when combo.SelectedItem is ComboBoxItem item => item.Tag as string ?? string.Empty,
                ComboBox combo => combo.SelectedItem as string ?? string.Empty,
                Grid grid => FolderIn(grid),
                StackPanel panel => string.Join(" ", panel.Children.OfType<CheckBox>()
                    .Where(c => c.IsChecked.GetValueOrDefault())
                    .Select(c => field.PlainRemoteList
                        ? FormatPlainUpstream(c.Tag as string ?? string.Empty)
                        : FormatUpstream(c.Tag as string ?? string.Empty))),
                _ => string.Empty
            };
        }

        /// <summary>
        /// The folder chosen in a picker row, without a trailing separator: rclone treats
        /// "C:\\Users\\Me\\" and "C:\\Users\\Me" the same, but the first reads as unfinished
        /// wherever the path is shown back to the user. A drive on its own keeps its slash,
        /// because "C:" alone does not mean the root of C.
        /// </summary>
        private static string FolderIn(Grid grid)
        {
            var text = grid.Children.OfType<TextBox>().FirstOrDefault()?.Text?.Trim() ?? string.Empty;

            return text.Length > 3 ? text.TrimEnd('\\', '/') : text;
        }

        /// <summary>
        /// One entry of a union's list: the location's root, written as rclone reads it, quoted
        /// when its name has a space. A path stored with an entry already is kept as it was.
        /// </summary>
        private string FormatPlainUpstream(string remote)
        {
            if (string.IsNullOrEmpty(remote))
            {
                return string.Empty;
            }

            var entry = CombineMembers.Split(StoredValue("upstreams"))
                .FirstOrDefault(e => string.Equals(CombineMembers.TargetOf(e), remote, StringComparison.OrdinalIgnoreCase))
                ?? remote + ":";

            return entry.Contains(' ') ? "\"" + entry + "\"" : entry;
        }

        /// <summary>
        /// Builds one entry of a combine/union upstream list. A remote whose name contains a
        /// space has to have the whole "dir=remote:" pair quoted, not just the remote part,
        /// or rclone rejects the list with "bare \" in non-quoted-field".
        /// </summary>
        private string FormatUpstream(string remote)
        {
            if (string.IsNullOrEmpty(remote))
            {
                return string.Empty;
            }

            // The left hand side becomes a folder inside the combined view, so an existing
            // one is kept exactly as it is. Rewriting it would rename that folder, and
            // anything pointing at the old name, without the user asking for it.
            var directory = ExistingUpstreamLabel(remote);

            if (string.IsNullOrEmpty(directory))
            {
                directory = new string(remote.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

                if (directory.Length == 0)
                {
                    directory = "remote";
                }
            }

            var pair = directory + "=" + remote + ":";
            return pair.Contains(' ') ? "\"" + pair + "\"" : pair;
        }

        private async void CreateButton_Click(object sender, RoutedEventArgs e)
        {
            var definition = SelectedType;
            if (definition == null || _nameBox == null)
            {
                return;
            }

            var name = _nameBox.Text?.Trim() ?? string.Empty;
            ErrorMessage = null;

            if (string.IsNullOrWhiteSpace(name))
            {
                ErrorMessage = LocalizationManager.Instance["RemoteNameRequired"];
                return;
            }

            if (!IsUsableName(name))
            {
                ErrorMessage = LocalizationManager.Instance["RemoteNameInvalid"];
                return;
            }

            // "f" would be read by rclone as drive F: of this computer, and everything done to
            // the new location would be done to that drive instead.
            if (_editingRemote == null && DriveSync.WPF.Services.RcloneGuard.IsDriveLetterName(name))
            {
                ErrorMessage = string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    LocalizationManager.Instance["RemoteNameDriveLetter"],
                    name.ToUpperInvariant());
                return;
            }

            if (_editingRemote == null && _existingRemotes.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                ErrorMessage = LocalizationManager.Instance["RemoteNameTaken"];
                return;
            }

            var options = new Dictionary<string, string>();
            string? wrappedRemote = null;
            var path = string.Empty;

            foreach (var field in definition.Fields)
            {
                var value = ReadValue(field);

                // An empty password while editing keeps the stored one, so it only counts as
                // missing when nothing is stored.
                var keepsStoredPassword =
                    _editingRemote != null &&
                    field.Kind == RemoteFieldKind.Password &&
                    _existingSettings.ContainsKey(field.Key);

                if (field.Required && string.IsNullOrWhiteSpace(value) && !keepsStoredPassword)
                {
                    ErrorMessage = string.Format(
                        LocalizationManager.Instance["FieldRequired"], LabelOf(field));
                    return;
                }

                if (field.Key == RemoteDefinitions.PathFieldKey)
                {
                    path = value;
                    continue;
                }

                if (field.Key == "remote" && field.Kind == RemoteFieldKind.Remote)
                {
                    wrappedRemote = value;
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(value))
                {
                    options[field.Key] = value;
                }
            }

            // A wrapper's target is written as "remote:folder".
            if (wrappedRemote != null)
            {
                options["remote"] = string.IsNullOrWhiteSpace(path)
                    ? wrappedRemote + ":"
                    : wrappedRemote + ":" + path.Trim('/');
            }

            foreach (var fixedOption in definition.FixedOptions)
            {
                options[fixedOption.Key] = fixedOption.Value;
            }

            // A new password for an existing encrypted location does not re-encrypt anything: what
            // is stored there was encrypted with the old one and can no longer be read with the new.
            if (_editingRemote != null &&
                string.Equals(definition.Type, "crypt", StringComparison.OrdinalIgnoreCase) &&
                (options.ContainsKey("password") || options.ContainsKey("password2") ||
                 (options.TryGetValue("filename_encryption", out var naming) &&
                  !string.Equals(naming, StoredValue("filename_encryption").Length == 0 ? "standard" : StoredValue("filename_encryption"), StringComparison.OrdinalIgnoreCase))) &&
                !await TypedConfirmation.AskAsync(
                    string.Format(LocalizationManager.Instance["CryptPasswordChangeTitle"], _editingRemote),
                    LocalizationManager.Instance["CryptPasswordChangeExplain"],
                    _editingRemote,
                    LocalizationManager.Instance["CryptPasswordChangeAccept"]))
            {
                return;
            }

            CreateButton.IsEnabled = false;

            try
            {
                if (_editingRemote != null)
                {
                    StatusMessage = LocalizationManager.Instance["SavingRemote"];
                    await _rcloneService.UpdateRemote(_editingRemote, options, CancellationToken.None);
                }
                else
                {
                    var signingIn = definition.RequiresSignIn ||
                                    (definition.OffersSignIn && _signInBox?.IsChecked == true);

                    if (signingIn)
                    {
                        // The browser opens on the provider's page; whichever account is
                        // approved there is the one this remote will use.
                        StatusMessage = LocalizationManager.Instance["WaitingForSignIn"];

                        // Against the user's own application registration where they gave one:
                        // a token obtained against a different registration is refused by the
                        // provider. The forms of this application's own kinds do not ask for
                        // these, so for those both are empty and rclone uses its own.
                        options.TryGetValue("client_id", out var clientId);
                        options.TryGetValue("client_secret", out var clientSecret);

                        options["token"] = await _rcloneService.AuthorizeRemote(
                            definition.Type, clientId, clientSecret, CancellationToken.None);
                    }

                    StatusMessage = LocalizationManager.Instance["CreatingRemote"];
                    // A browser based provider needs one more step after the token is
                    // written: pointing the new location at the storage belonging to the
                    // account that just signed in.
                    await _rcloneService.CreateRemote(
                        name, definition.Type, options, signingIn, CancellationToken.None);
                }

                // Prove it actually works rather than just reporting that it was written.
                StatusMessage = LocalizationManager.Instance["TestingRemote"];
                var failure = await _rcloneService.TestRemote(name, CancellationToken.None);

                if (failure != null)
                {
                    ErrorMessage = string.Format(
                        LocalizationManager.Instance["RemoteCreatedButUnreachable"], failure);
                    StatusMessage = string.Empty;
                    CreateButton.IsEnabled = true;
                    return;
                }

                CreatedRemoteName = _editingRemote ?? name;
                if (Host != null)
                {
                    Host.DialogResult = true;
                }
            }
            catch (Exception ex)
            {
                ErrorMessage = string.Format(
                    LocalizationManager.Instance["RemoteCreateFailed"],
                    ex.Message.Split('\n')[0].Trim());
                StatusMessage = string.Empty;
                CreateButton.IsEnabled = true;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (Host != null)
            {
                Host.DialogResult = false;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>The form as a window of its own, as the WPF app has it.</summary>
    public sealed class AddRemoteDialog : ModalWindow
    {
        private readonly AddRemoteView _view;

        public AddRemoteDialog(
            IRcloneService rcloneService,
            IEnumerable<string> existingRemotes,
            string? editingRemote = null,
            string? editingType = null,
            string? editingKey = null,
            RemoteTypeDefinition? builtDefinition = null)
        {
            _view = new AddRemoteView(rcloneService, existingRemotes, editingRemote, editingType, editingKey, builtDefinition) { Host = this };
            Content = _view;
            Title = _view.WindowTitle;
            Resizable = true;
            SizeTo(640, 700);
        }

        /// <summary>Name of the remote once it has been created.</summary>
        public string CreatedRemoteName => _view.CreatedRemoteName;
    }
}
