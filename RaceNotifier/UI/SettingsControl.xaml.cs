using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RaceNotifier.Settings;
using RaceNotifier.Telemetry;
using SimHub.Plugins.Styles;

namespace RaceNotifier.UI
{
    public partial class SettingsControl : UserControl
    {
        private readonly RaceNotifierPlugin _plugin;

        // ActionIndexes whose rows are currently expanded; survives RebuildMessages().
        private readonly HashSet<int> _expanded = new HashSet<int>();

        public SettingsControl()
        {
            InitializeComponent();
        }

        public SettingsControl(RaceNotifierPlugin plugin) : this()
        {
            _plugin = plugin;

            if (_plugin?.Settings != null)
            {
                _plugin.Settings.EnsureInitialized();
                SenderNameBox.Text = _plugin.Settings.SenderName ?? "";
                PrefixCheck.IsChecked = _plugin.Settings.PrefixSenderName;
                PluginEnabledCheck.IsChecked = _plugin.Settings.PluginEnabled;
                AutoMessagesCheck.IsChecked = _plugin.Settings.AutoMessagesEnabled;
                AllowReplayCheck.IsChecked = _plugin.Settings.AllowAutoDuringReplay;
                AllowSpectateCheck.IsChecked = _plugin.Settings.AllowAutoWhileSpectating;
            }

            SenderNameBox.TextChanged += (s, e) =>
            {
                if (_plugin?.Settings != null)
                {
                    _plugin.Settings.SenderName = SenderNameBox.Text;
                    Persist();
                }
            };
            PrefixCheck.Checked += (s, e) => SetPrefix(true);
            PrefixCheck.Unchecked += (s, e) => SetPrefix(false);

            PluginEnabledCheck.Checked += (s, e) => SetPluginEnabled(true);
            PluginEnabledCheck.Unchecked += (s, e) => SetPluginEnabled(false);

            // Persist() rebuilds the trigger plan, so flipping any of these takes effect on the
            // very next telemetry tick — no restart, no reopening the panel.
            WireSetting(AutoMessagesCheck, v => _plugin.Settings.AutoMessagesEnabled = v);
            WireSetting(AllowReplayCheck, v => _plugin.Settings.AllowAutoDuringReplay = v);
            WireSetting(AllowSpectateCheck, v => _plugin.Settings.AllowAutoWhileSpectating = v);

            AddMessageButton.Click += (s, e) => AddPreset();

            AddDestinationButton.Click += (s, e) =>
            {
                var type = DestTypeCombo.SelectedIndex == 1
                    ? DestinationType.CustomWebhook
                    : DestinationType.Discord;
                string baseName = type == DestinationType.CustomWebhook ? "Custom webhook " : "Discord ";
                var added = new Destination
                {
                    Name = baseName + (_plugin.Settings.Destinations.Count + 1),
                    Type = type
                };
                // Copy-on-write: see the note on ReplaceDestinations.
                var next = new List<Destination>(_plugin.Settings.Destinations) { added };
                ReplaceDestinations(next);
                RebuildDestinations();
                RebuildMessages();
            };

            RebuildDestinations();
            RebuildMessages();
            BuildHelpTab();
            VariablesHelp.Text = VariableHelpText();
        }

        private void SetPrefix(bool value)
        {
            if (_plugin?.Settings != null)
            {
                _plugin.Settings.PrefixSenderName = value;
                Persist();
            }
        }

        /// <summary>Binds a global on/off toggle to a settings field, persisting on every change.</summary>
        private void WireSetting(SHToggleCheckbox box, Action<bool> set)
        {
            box.Checked += (s, e) => { if (_plugin?.Settings != null) { set(true); Persist(); } };
            box.Unchecked += (s, e) => { if (_plugin?.Settings != null) { set(false); Persist(); } };
        }

        private void SetPluginEnabled(bool value)
        {
            if (_plugin?.Settings != null)
            {
                _plugin.Settings.PluginEnabled = value;
                Persist();
            }
        }

        private void Persist()
        {
            try { _plugin?.PersistSettings(); } catch { /* best effort */ }
        }

        // ---------- copy-on-write list edits ----------
        //
        // Since automatic triggers landed, NotificationDispatcher.FireByActionIndex also runs on
        // SimHub's DATA thread, where it LINQs over Presets and Destinations. Mutating those lists
        // in place from the WPF thread while that enumeration is in flight throws
        // "Collection was modified" on the data thread - a far worse place to throw than the UI.
        //
        // Swapping in a whole new list instead means any enumeration already running simply
        // finishes against the old instance. The reference assignment itself is atomic.

        private void ReplacePresets(List<Preset> next)
        {
            _plugin.Settings.Presets = next;
            Persist();
        }

        private void ReplaceDestinations(List<Destination> next)
        {
            _plugin.Settings.Destinations = next;
            Persist();
        }

        // ---------- Destinations tab ----------

        private void RebuildDestinations()
        {
            DestinationsContainer.Children.Clear();
            if (_plugin?.Settings == null)
                return;

            if (_plugin.Settings.Destinations.Count == 0)
            {
                DestinationsContainer.Children.Add(new TextBlock
                {
                    Text = "No destinations yet. Pick a type and click \"+ Add destination\".",
                    Opacity = 0.8,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                return;
            }

            foreach (var dest in _plugin.Settings.Destinations)
            {
                DestinationsContainer.Children.Add(BuildDestinationRow(dest));
            }
        }

        private UIElement BuildDestinationRow(Destination dest)
        {
            var sub = new SHSubSection { Title = dest.Name };
            var panel = new StackPanel { Margin = new Thickness(2) };

            panel.Children.Add(new TextBlock { Text = "Name", Margin = new Thickness(0, 0, 0, 2) });
            var nameBox = new TextBox { Text = dest.Name ?? "", Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
            nameBox.TextChanged += (s, e) =>
            {
                dest.Name = nameBox.Text;
                sub.Title = dest.Name;
                Persist();
            };
            panel.Children.Add(nameBox);

            bool isWebhook = dest.Type == DestinationType.CustomWebhook;

            // Type label so the user can tell Discord vs custom-webhook rows apart.
            panel.Children.Add(new TextBlock
            {
                Text = isWebhook ? "Type: Custom webhook" : "Type: Discord",
                Opacity = 0.7,
                Margin = new Thickness(0, 0, 0, 6)
            });

            panel.Children.Add(new TextBlock
            {
                Text = isWebhook ? "Webhook URL" : "Discord webhook URL",
                Margin = new Thickness(0, 8, 0, 2)
            });
            var urlBox = new TextBox
            {
                Text = (isWebhook ? dest.WebhookUrl : dest.DiscordWebhookUrl) ?? "",
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            panel.Children.Add(urlBox);

            // Live warning when this destination has no usable URL for its type.
            var urlWarn = new TextBlock
            {
                Text = "⚠ No URL — this destination can't send.",
                Foreground = Brushes.Orange,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = dest.HasUsableTarget ? Visibility.Collapsed : Visibility.Visible
            };
            panel.Children.Add(urlWarn);

            urlBox.TextChanged += (s, e) =>
            {
                if (isWebhook) dest.WebhookUrl = urlBox.Text;
                else dest.DiscordWebhookUrl = urlBox.Text;
                urlWarn.Visibility = dest.HasUsableTarget ? Visibility.Collapsed : Visibility.Visible;
                Persist();
                RebuildMessages(); // refresh type-aware message warnings (Messages tab; no focus theft)
            };

            // Body-format picker — custom webhook only.
            if (isWebhook)
            {
                panel.Children.Add(new TextBlock { Text = "Body format", Margin = new Thickness(0, 8, 0, 2) });
                var fmt = new ComboBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
                fmt.Items.Add("JSON ({\"content\": message})");
                fmt.Items.Add("Plain text");
                fmt.SelectedIndex = dest.WebhookBodyFormat == WebhookBodyFormat.PlainText ? 1 : 0;
                fmt.SelectionChanged += (s, e) =>
                {
                    dest.WebhookBodyFormat = fmt.SelectedIndex == 1
                        ? WebhookBodyFormat.PlainText
                        : WebhookBodyFormat.Json;
                    Persist();
                };
                panel.Children.Add(fmt);
            }

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };

            var testBtn = new SHButtonPrimary { Content = "Send test", Margin = new Thickness(0, 0, 8, 0) };
            testBtn.Click += (s, e) =>
            {
                _plugin.Dispatcher?.SendTest(dest, "Race Notifier test message");
            };
            buttons.Children.Add(testBtn);

            var removeBtn = new SHButtonSecondary { Content = "Remove" };
            removeBtn.Click += (s, e) =>
            {
                var remaining = _plugin.Settings.Destinations.Where(d => d != dest).ToList();
                // Drop this destination from any preset that targeted it. The dispatcher calls
                // .Contains on these lists from the data thread, so replace rather than Remove.
                foreach (var preset in _plugin.Settings.Presets)
                {
                    if (preset?.TargetDestinationIds == null) continue;
                    if (!preset.TargetDestinationIds.Contains(dest.Id)) continue;
                    preset.TargetDestinationIds =
                        preset.TargetDestinationIds.Where(id => id != dest.Id).ToList();
                }
                ReplaceDestinations(remaining);
                RebuildDestinations();
                RebuildMessages();
            };
            buttons.Children.Add(removeBtn);

            panel.Children.Add(buttons);
            sub.Content = panel;
            return sub;
        }

        // ---------- Messages tab ----------

        private void AddPreset()
        {
            if (_plugin?.Settings == null)
                return;

            // Hard cap. Init registers exactly MaxMessages bindable actions, so an 11th message
            // could never be bound to a button. The button is disabled at the cap; this is belt
            // and braces.
            if (!_plugin.Settings.CanAddPreset())
                return;

            int idx = _plugin.Settings.NextFreeActionIndex();
            if (idx < 1)
                return; // no free slot - should be unreachable given CanAddPreset above

            _expanded.Add(idx); // open the new row for immediate editing

            var next = new List<Preset>(_plugin.Settings.Presets) { new Preset { ActionIndex = idx } };
            ReplacePresets(next);
            RebuildMessages();
        }

        private void RemovePreset(Preset preset)
        {
            if (_plugin?.Settings == null)
                return;

            string label = string.IsNullOrWhiteSpace(preset.Name) ? ("Message " + preset.ActionIndex) : preset.Name;
            var r = MessageBox.Show(
                "Remove \"" + label + "\"? This can't be undone.",
                "Remove message",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes)
                return;

            _expanded.Remove(preset.ActionIndex);
            // The action stays registered; its index is reusable by the next AddPreset.
            ReplacePresets(_plugin.Settings.Presets.Where(p => p != preset).ToList());
            RebuildMessages();
        }

        private void MovePreset(Preset preset, int delta)
        {
            if (_plugin?.Settings == null)
                return;
            var next = new List<Preset>(_plugin.Settings.Presets);
            int i = next.IndexOf(preset);
            int j = i + delta;
            if (i < 0 || j < 0 || j >= next.Count)
                return;
            next.RemoveAt(i);
            next.Insert(j, preset);
            ReplacePresets(next);
            RebuildMessages();
        }

        /// <summary>
        /// Greys the add button and updates the "N of 10" hint. 10 is a hard cap: Init registers
        /// exactly 10 bindable actions, so an 11th message could never be bound to a button.
        /// </summary>
        private void UpdateAddMessageState()
        {
            int count = _plugin?.Settings?.Presets?.Count ?? 0;
            bool canAdd = count < RaceNotifierSettings.MaxMessages;

            AddMessageButton.IsEnabled = canAdd;
            MessageCountHint.Text = count + " of " + RaceNotifierSettings.MaxMessages + " messages used"
                + (canAdd ? "" : " — remove one to add another.");
            MessageCountHint.Opacity = canAdd ? 0.7 : 1.0;
        }

        private void RebuildMessages()
        {
            MessagesContainer.Children.Clear();
            UpdateAddMessageState();
            if (_plugin?.Settings == null)
                return;

            if (_plugin.Settings.Presets.Count == 0)
            {
                MessagesContainer.Children.Add(new TextBlock
                {
                    Text = "No messages yet. Click \"+ Add message\".",
                    Opacity = 0.8,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                return;
            }

            foreach (var preset in _plugin.Settings.Presets)
                MessagesContainer.Children.Add(BuildMessageRow(preset));
        }

        // ---------- automatic triggers ----------

        // Index <-> enum maps kept explicit so the UI never depends on enum numeric ordering.
        private static readonly TriggerKind[] TriggerOrder =
        {
            TriggerKind.ButtonOnly, TriggerKind.Flag, TriggerKind.EnteringPit,
            TriggerKind.LeavingPit, TriggerKind.FastestLap
        };

        private static readonly string[] TriggerLabels =
        {
            "Never — button only",
            "A flag comes out",
            "I enter the pit lane",
            "I leave the pit lane",
            "I beat my best lap"
        };

        private static readonly FlagKind[] FlagOrder =
        {
            FlagKind.Green, FlagKind.Yellow, FlagKind.Blue, FlagKind.White,
            FlagKind.Black, FlagKind.Orange, FlagKind.Checkered,
            FlagKind.Caution, FlagKind.TenToGo, FlagKind.FiveToGo, FlagKind.OneLapToGreen
        };

        private static readonly string[] FlagLabels =
        {
            "Green", "Yellow", "Blue", "White", "Black", "Orange (meatball)", "Checkered",
            // Suffixed rather than hidden: hiding them would look broken to an iRacing user, and
            // silently mislead everyone else about why a message never sends.
            "Caution / full-course yellow (iRacing)",
            "10 to go (iRacing)",
            "5 to go (iRacing)",
            "One lap to green (iRacing)"
        };

        /// <summary>
        /// The "Send automatically when" block: trigger dropdown, a flag dropdown that only appears
        /// for flag triggers, and the four session tickboxes.
        /// </summary>
        private void BuildTriggerBlock(StackPanel body, Preset preset, TextBlock headerAuto)
        {
            body.Children.Add(new SHSectionSeparator { Margin = new Thickness(0, 10, 0, 0) });
            body.Children.Add(new TextBlock { Text = "Send automatically when", Margin = new Thickness(0, 6, 0, 2) });

            var trigRow = new StackPanel { Orientation = Orientation.Horizontal };
            var trigCombo = new ComboBox { Width = 200, VerticalAlignment = VerticalAlignment.Center };
            foreach (var label in TriggerLabels) trigCombo.Items.Add(label);

            var flagCombo = new ComboBox
            {
                Width = 250,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (var label in FlagLabels) flagCombo.Items.Add(label);

            trigRow.Children.Add(trigCombo);
            trigRow.Children.Add(flagCombo);
            body.Children.Add(trigRow);

            var iracingNote = new TextBlock
            {
                Text = "iRacing only — this message stays silent in other sims.",
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            body.Children.Add(iracingNote);

            // Session tickboxes
            var sessionLabel = new TextBlock { Text = "Only in these sessions", Margin = new Thickness(0, 8, 0, 2) };
            body.Children.Add(sessionLabel);

            var sessionRow = new StackPanel { Orientation = Orientation.Horizontal };
            var practice = new CheckBox { Content = "Practice", IsChecked = preset.FireInPractice, Margin = new Thickness(0, 0, 12, 0) };
            var qualifying = new CheckBox { Content = "Qualifying", IsChecked = preset.FireInQualifying, Margin = new Thickness(0, 0, 12, 0) };
            var race = new CheckBox { Content = "Race", IsChecked = preset.FireInRace, Margin = new Thickness(0, 0, 12, 0) };
            var other = new CheckBox { Content = "Other", IsChecked = preset.FireInOther };
            sessionRow.Children.Add(practice);
            sessionRow.Children.Add(qualifying);
            sessionRow.Children.Add(race);
            sessionRow.Children.Add(other);
            body.Children.Add(sessionRow);

            var sessionNote = new TextBlock
            {
                Text = "\"Other\" covers warmup, hotlap, testing, and any session name the game reports "
                     + "that we don't recognise.",
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            body.Children.Add(sessionNote);

            var noSessionWarn = new TextBlock
            {
                Text = "⚠ No sessions ticked — this message can never send automatically.",
                Foreground = Brushes.Orange,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            body.Children.Add(noSessionWarn);

            var autoHint = new TextBlock
            {
                Text = "Automatic sends are at least "
                     + Notifications.NotificationDispatcher.TriggerCooldownFloorSeconds
                     + " seconds apart even if the cooldown above is lower. Replays and spectating are "
                     + "muted unless you allow them on the General tab.",
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            body.Children.Add(autoHint);

            Action sync = () =>
            {
                bool auto = preset.Trigger != TriggerKind.ButtonOnly;
                bool isFlag = preset.Trigger == TriggerKind.Flag;

                flagCombo.Visibility = isFlag ? Visibility.Visible : Visibility.Collapsed;
                iracingNote.Visibility = (isFlag && FlagKinds.IsIRacingOnly(preset.TriggerFlag))
                    ? Visibility.Visible : Visibility.Collapsed;

                var autoVis = auto ? Visibility.Visible : Visibility.Collapsed;
                sessionLabel.Visibility = autoVis;
                sessionRow.Visibility = autoVis;
                sessionNote.Visibility = autoVis;
                autoHint.Visibility = autoVis;

                bool anySession = preset.FireInPractice || preset.FireInQualifying
                                  || preset.FireInRace || preset.FireInOther;
                noSessionWarn.Visibility = (auto && !anySession) ? Visibility.Visible : Visibility.Collapsed;

                headerAuto.Visibility = autoVis;
                // Array.IndexOf returns -1 for a value not in the list, and settings are
                // hand-editable JSON that C# does not range-check on deserialization. Indexing
                // directly would throw and take the whole settings panel down on open.
                headerAuto.Text = "  ⏱ " + (isFlag
                    ? LabelAt(FlagLabels, Array.IndexOf(FlagOrder, preset.TriggerFlag), "flag")
                    : LabelAt(TriggerLabels, Array.IndexOf(TriggerOrder, preset.Trigger), "automatic"));
            };

            // Set the selection BEFORE subscribing. RebuildMessages() constructs every row, and a
            // SelectionChanged handler attached first would fire for all of them and cause a
            // Persist() storm on load. (Same pattern as the destination body-format combo.)
            trigCombo.SelectedIndex = Math.Max(0, Array.IndexOf(TriggerOrder, preset.Trigger));
            flagCombo.SelectedIndex = Math.Max(0, Array.IndexOf(FlagOrder, preset.TriggerFlag));
            sync();

            trigCombo.SelectionChanged += (s, e) =>
            {
                int i = trigCombo.SelectedIndex;
                if (i < 0 || i >= TriggerOrder.Length) return;
                preset.Trigger = TriggerOrder[i];
                sync();
                Persist();
            };
            flagCombo.SelectionChanged += (s, e) =>
            {
                int i = flagCombo.SelectedIndex;
                if (i < 0 || i >= FlagOrder.Length) return;
                preset.TriggerFlag = FlagOrder[i];
                sync();
                Persist();
            };

            WireSessionCheck(practice, v => preset.FireInPractice = v, sync);
            WireSessionCheck(qualifying, v => preset.FireInQualifying = v, sync);
            WireSessionCheck(race, v => preset.FireInRace = v, sync);
            WireSessionCheck(other, v => preset.FireInOther = v, sync);
        }

        /// <summary>Safe label lookup — an unrecognised persisted enum falls back instead of throwing.</summary>
        private static string LabelAt(string[] labels, int index, string fallback)
        {
            return (index >= 0 && index < labels.Length) ? labels[index] : fallback;
        }

        private void WireSessionCheck(CheckBox box, Action<bool> set, Action sync)
        {
            box.Checked += (s, e) => { set(true); sync(); Persist(); };
            box.Unchecked += (s, e) => { set(false); sync(); Persist(); };
        }

        /// <summary>
        /// Short pointer for the Messages tab. Only the token names — the full descriptions ran
        /// together into an unreadable wall of text here, so the real table lives on the Help tab.
        /// Still generated from the catalog so a new variable shows up automatically.
        /// </summary>
        private static string VariableHelpText()
        {
            var tokens = string.Join("  ", VariableCatalog.Entries.Select(e => "{" + e.Token + "}"));
            return "Variables — type " + tokens
                 + " in a message and they're filled in live when it sends. "
                 + "See the Help tab for what each one does, with examples.";
        }

        /// <summary>
        /// Two-column variables table: token on the left, description on the right. Built from
        /// VariableCatalog, so adding a variable adds a row here with no UI change.
        /// </summary>
        private static UIElement BuildVariablesTable()
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            int row = 0;
            foreach (var entry in VariableCatalog.Entries)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var token = new TextBlock
                {
                    Text = "{" + entry.Token + "}",
                    FontFamily = new FontFamily("Consolas"),
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 2, 18, 2),
                    VerticalAlignment = VerticalAlignment.Top
                };
                Grid.SetRow(token, row);
                Grid.SetColumn(token, 0);
                grid.Children.Add(token);

                var description = new TextBlock
                {
                    Text = entry.Description,
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.85,
                    Margin = new Thickness(0, 2, 0, 2)
                };
                Grid.SetRow(description, row);
                Grid.SetColumn(description, 1);
                grid.Children.Add(description);

                row++;
            }
            return grid;
        }

        /// <summary>A TextBlock built from alternating (text, bold) segments — for readable help copy.</summary>
        private static TextBlock RichLine(params ValueTuple<string, bool>[] segments)
        {
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), LineHeight = 18 };
            foreach (var seg in segments)
                tb.Inlines.Add(new System.Windows.Documents.Run(seg.Item1)
                { FontWeight = seg.Item2 ? FontWeights.Bold : FontWeights.Normal });
            return tb;
        }

        /// <summary>
        /// A fast collapsible section: an always-visible clickable header (chevron + supplied header)
        /// over a body that shows/hides instantly via Visibility (no layout gap when collapsed).
        /// onToggle(bool) fires when the open state changes. (We do NOT use SHContentExpander — it does
        /// not reveal its Content when IsExpanded is toggled imperatively. The click pattern below is the
        /// same proven Transparent-background + MouseLeftButtonUp used by the reorder arrows.)
        /// </summary>
        private UIElement MakeFastExpander(UIElement header, UIElement body, bool startExpanded, Action<bool> onToggle = null)
        {
            var chevron = new TextBlock
            {
                Text = startExpanded ? "▾" : "▸",
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.8
            };

            body.Visibility = startExpanded ? Visibility.Visible : Visibility.Collapsed;

            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Background = Brushes.Transparent, // make the whole row hit-testable
                Cursor = System.Windows.Input.Cursors.Hand
            };
            headerRow.Children.Add(chevron);
            headerRow.Children.Add(header);
            headerRow.MouseLeftButtonUp += (s, e) =>
            {
                bool open = body.Visibility != Visibility.Visible;
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                chevron.Text = open ? "▾" : "▸";
                onToggle?.Invoke(open);
            };

            var holder = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
            holder.Children.Add(headerRow);
            holder.Children.Add(body);
            return holder;
        }

        /// <summary>Wraps a Help example in an outlined card and bumps its overall text size so the
        /// dropdowns read as distinct, obvious sections.</summary>
        private static Border ExampleCard(UIElement inner)
        {
            var card = new Border
            {
                Child = inner,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x5a, 0x61, 0x70)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 6, 10, 8),
                Margin = new Thickness(0, 6, 0, 0)
            };
            // FontSize is an inherited property — flows to every child TextBlock that doesn't set its own.
            card.SetValue(System.Windows.Documents.TextElement.FontSizeProperty, 14.0);
            return card;
        }

        private void BuildHelpTab()
        {
            HelpContainer.Children.Clear();

            // Overview (moved from the old top-of-page description).
            HelpContainer.Children.Add(RichLine(
                ("Send preset messages to Discord or a custom webhook when you press a bound wheel button.", false)));

            // Two columns: Quick start | Notes.
            var cols = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var quick = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            quick.Children.Add(new TextBlock { Text = "Quick start", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            quick.Children.Add(RichLine(("1.  ", true), ("Destinations", true), (" tab → add a ", false), ("Discord", true), (" or ", false), ("Custom webhook", true), (", paste the URL.", false)));
            quick.Children.Add(RichLine(("2.  ", true), ("Messages", true), (" tab → ", false), ("+ Add message", true), (", type text, tick a destination, set a cooldown.", false)));
            quick.Children.Add(RichLine(("3.  ", true), ("Bind it", true), (" — click the bind button on the message row.", false)));
            quick.Children.Add(RichLine(("4.  ", true), ("Press the button → your message sends.", false)));
            Grid.SetColumn(quick, 0);
            cols.Children.Add(quick);

            var notes = new StackPanel();
            notes.Children.Add(new TextBlock { Text = "Notes", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            notes.Children.Add(RichLine(("•  ", false), ("Plugin enabled", true), (" (top) mutes everything when off.", false)));
            notes.Children.Add(RichLine(("•  ", false), ("Cooldown", true), (" ignores rapid repeat presses.", false)));
            notes.Children.Add(RichLine(("•  Use ", false), ("{flag}", true), (", ", false), ("{lap}", true), (", ", false), ("{position}", true), (" or ", false), ("{laptime}", true), (" to insert live telemetry.", false)));
            notes.Children.Add(RichLine(("•  ", false), ("Automatic messages", true), (" — a message can send itself on a flag, pit entry/exit or a personal best. Set it per message.", false)));
            notes.Children.Add(RichLine(("•  Up to ", false), ("10 messages", true), (". Every slot is bindable from the moment you add it — no restart.", false)));
            notes.Children.Add(RichLine(("•  Dashboard props ", false), ("LastSendStatus", true), ("; events ", false), ("MessageSent", true), ("/", false), ("MessageFailed", true), (" drive sounds/LEDs.", false)));
            Grid.SetColumn(notes, 1);
            cols.Children.Add(notes);
            HelpContainer.Children.Add(cols);

            // Examples (collapsible, fast).
            HelpContainer.Children.Add(new TextBlock { Text = "Examples", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 2) });

            // Variables example.
            var varsBody = new StackPanel { Margin = new Thickness(20, 4, 4, 8) };
            varsBody.Children.Add(new TextBlock
            {
                Text = "Type any of these in a message. They're filled in live when it sends.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            });
            varsBody.Children.Add(BuildVariablesTable());
            varsBody.Children.Add(new TextBlock { FontFamily = new FontFamily("Consolas"), Text = "You type:  Box now, flag {flag}", Margin = new Thickness(0, 0, 0, 2) });
            varsBody.Children.Add(new TextBlock { FontFamily = new FontFamily("Consolas"), Text = "Sends:     Box now, flag Yellow   (\"none\" when clear)", Margin = new Thickness(0, 0, 0, 8) });
            varsBody.Children.Add(new TextBlock { FontFamily = new FontFamily("Consolas"), Text = "You type:  PB! {laptime} on lap {lap}, P{position}", Margin = new Thickness(0, 0, 0, 2) });
            varsBody.Children.Add(new TextBlock { FontFamily = new FontFamily("Consolas"), Text = "Sends:     PB! 1:32.456 on lap 12, P4", Margin = new Thickness(0, 0, 0, 8) });
            varsBody.Children.Add(new TextBlock { Text = "{laptime} shows \"--\" until you complete a lap. Unknown variables are left exactly as you typed them.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
            // Expanded by default: the Messages tab now points people here for the variable list,
            // so landing on a collapsed card would be a dead end.
            HelpContainer.Children.Add(ExampleCard(MakeFastExpander(
                new TextBlock { Text = "Variables — {flag}, {lap}, {position}, {laptime}", FontWeight = FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                varsBody, true)));

            // Automatic messages example.
            var autoBody = new StackPanel { Margin = new Thickness(20, 4, 4, 8) };
            autoBody.Children.Add(RichLine(("Expand a message on the ", false), ("Messages", true), (" tab and pick something under ", false), ("Send automatically when", true), (". The message still works on its bound button as well.", false)));
            autoBody.Children.Add(RichLine(("Triggers fire on the ", false), ("change", true), (", not the state. A yellow that stays out sends once, not every second.", false)));
            autoBody.Children.Add(RichLine(("Getting into the car", true), (" never sends \"entering the pit lane\", even though the car is sat in the box at that moment — a pit entry only counts once you've actually driven. ", false), ("Resetting or being towed to the pits", true), (" doesn't count either: a reset drops you straight into your box, while driving in passes through the pit lane first.", false)));
            autoBody.Children.Add(RichLine(("Leaving", true), (" the pits always counts, including the first time you pull out at the start of a session.", false)));
            autoBody.Children.Add(RichLine(("\"I beat my best lap\"", true), (" means your own session best got faster — so the first timed lap of a session doesn't send.", false)));
            autoBody.Children.Add(RichLine(("Automatic sends are at least ", false), (Notifications.NotificationDispatcher.TriggerCooldownFloorSeconds + " seconds apart", true), (", even if you set a lower cooldown.", false)));
            autoBody.Children.Add(RichLine(("Replays and spectating are muted by default — turn them on under ", false), ("General", true), (" if you want them.", false)));
            autoBody.Children.Add(RichLine(("New messages start as ", false), ("Race only", true), (". If you're testing in practice, tick ", false), ("Practice", true), (" or nothing will send.", false)));
            autoBody.Children.Add(RichLine(("The four ", false), ("(iRacing)", true), (" flags — caution and the 10/5/one-lap countdowns — have no equivalent in other sims and stay silent there. There is no ", false), ("red flag", true), (" in SimHub's portable telemetry.", false)));
            autoBody.Children.Add(RichLine(("Troubleshooting: put ", false), ("TriggerArmed", true), (", ", false), ("SessionKind", true), (", ", false), ("LastTriggerMatched", true), (" and ", false), ("IRacingRawActive", true), (" on a dashboard to see exactly what the plugin thinks is happening.", false)));
            HelpContainer.Children.Add(ExampleCard(MakeFastExpander(
                new TextBlock { Text = "Automatic messages — flags, pits, personal bests", FontWeight = FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                autoBody, false)));

            // Binding example.
            var bindBody = new StackPanel { Margin = new Thickness(20, 4, 4, 8) };
            bindBody.Children.Add(RichLine(("Each message is a bindable action ", false), ("RaceNotifierPlugin.SendMessageN", true), (" (N = the number on the message's row). Bind it to a button; SimHub press types (Short / Long / Short-and-long) apply.", false)));
            bindBody.Children.Add(RichLine(("1.  Expand the message on the ", false), ("Messages", true), (" tab.", false)));
            bindBody.Children.Add(RichLine(("2.  Under ", false), ("Bind button", true), (", click the box.", false)));
            bindBody.Children.Add(RichLine(("3.  Press the wheel/controller button you want.", false)));
            bindBody.Children.Add(RichLine(("4.  Done — pressing that button now sends the message.", false)));
            HelpContainer.Children.Add(ExampleCard(MakeFastExpander(
                new TextBlock { Text = "Binding a button", FontWeight = FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                bindBody, false)));

            // Webhooks example.
            var webBody = new StackPanel { Margin = new Thickness(20, 4, 4, 8) };
            webBody.Children.Add(RichLine(("Discord:", true), (" Server Settings → Integrations → Webhooks → New Webhook → Copy URL. Then Destinations → Discord → + Add destination → paste.", false)));
            webBody.Children.Add(RichLine(("Custom webhook:", true), (" Destinations → Custom webhook → + Add destination → paste any endpoint URL → pick ", false), ("Body format", true), (" (JSON for Discord-style, Plain text for raw).", false)));
            HelpContainer.Children.Add(ExampleCard(MakeFastExpander(
                new TextBlock { Text = "Webhooks — Discord & custom", FontWeight = FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                webBody, false)));
        }

        private static string TitleFor(Preset preset)
        {
            return string.IsNullOrWhiteSpace(preset.Name) ? ("Message " + preset.ActionIndex) : preset.Name;
        }

        /// <summary>
        /// A borderless, clickable reorder arrow. Rendered as a plain TextBlock (which gets WPF
        /// font fallback, unlike the SimHub button font) so the arrow glyph shows crisp with no
        /// button background. Greyed and inert when <paramref name="enabled"/> is false.
        /// </summary>
        private UIElement MakeReorderArrow(string glyph, string tip, bool enabled, Action onClick)
        {
            var tb = new TextBlock
            {
                Text = glyph,
                FontSize = 26,
                FontWeight = FontWeights.Bold,
                Foreground = enabled ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66)),
                // Transparent (not null) so the whole bounds is hit-testable, not just the glyph pixels.
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(8, 0, 4, 0),
                Padding = new Thickness(4, 2, 4, 2),
                ToolTip = tip
            };
            if (enabled)
            {
                tb.Cursor = System.Windows.Input.Cursors.Hand;
                tb.MouseLeftButtonUp += (s, e) => onClick();
            }
            return tb;
        }

        private UIElement BuildMessageRow(Preset preset)
        {
            int idx = preset.ActionIndex;

            // Outer grid: [Enabled] [Expander(title -> body)] [Up] [Down]
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // --- Header (inside expander): title + action name + warning glyph ---
            var headerSp = new StackPanel { Orientation = Orientation.Horizontal };
            var titleText = new TextBlock
            {
                Text = TitleFor(preset),
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            headerSp.Children.Add(titleText);
            headerSp.Children.Add(new TextBlock
            {
                Text = "  (" + _plugin.ActionPrefix + ".SendMessage" + idx + ")",
                Opacity = 0.6,
                VerticalAlignment = VerticalAlignment.Center
            });
            // Badge so an automatic message is identifiable with the row collapsed.
            var headerAuto = new TextBlock
            {
                Opacity = 0.75,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            headerSp.Children.Add(headerAuto);

            var headerWarn = new TextBlock
            {
                Text = "  ⚠",
                Foreground = Brushes.Orange,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            headerSp.Children.Add(headerWarn);

            // --- Body (expander content) ---
            var body = new StackPanel { Margin = new Thickness(2, 6, 2, 2) };

            var bodyWarn = new TextBlock
            {
                Foreground = Brushes.Orange,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed
            };
            body.Children.Add(bodyWarn);

            // Live warning refresh (header glyph + body line), no full rebuild.
            Action refreshWarnings = () =>
            {
                var reason = PresetValidation.Describe(preset, _plugin.Settings.Destinations);
                if (reason == null)
                {
                    headerWarn.Visibility = Visibility.Collapsed;
                    bodyWarn.Visibility = Visibility.Collapsed;
                }
                else
                {
                    headerWarn.Visibility = Visibility.Visible;
                    headerWarn.ToolTip = reason;
                    bodyWarn.Text = "⚠ " + reason;
                    bodyWarn.Visibility = Visibility.Visible;
                }
            };

            // Name (optional)
            body.Children.Add(new TextBlock { Text = "Message name (optional)", Margin = new Thickness(0, 0, 0, 2) });
            var nameBox = new TextBox { Text = preset.Name ?? "", Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
            nameBox.TextChanged += (s, e) =>
            {
                preset.Name = nameBox.Text;
                titleText.Text = TitleFor(preset); // update header in place (no rebuild, keeps focus)
                Persist();
            };
            body.Children.Add(nameBox);

            // Message text
            body.Children.Add(new TextBlock { Text = "Message", Margin = new Thickness(0, 8, 0, 2) });
            var textBox = new TextBox { Text = preset.Text ?? "", HorizontalAlignment = HorizontalAlignment.Stretch };
            textBox.TextChanged += (s, e) =>
            {
                preset.Text = textBox.Text;
                Persist();
                refreshWarnings();
            };
            body.Children.Add(textBox);

            // Cooldown
            var cdPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            cdPanel.Children.Add(new TextBlock { Text = "Cooldown — ignore repeat presses for", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            var cdBox = new TextBox { Text = preset.CooldownSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), Width = 60 };
            cdBox.TextChanged += (s, e) =>
            {
                if (double.TryParse(cdBox.Text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0)
                {
                    preset.CooldownSeconds = v;
                    Persist();
                }
            };
            cdPanel.Children.Add(cdBox);
            cdPanel.Children.Add(new TextBlock { Text = "seconds", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            body.Children.Add(cdPanel);

            BuildTriggerBlock(body, preset, headerAuto);

            // Destination selection
            body.Children.Add(new TextBlock { Text = "Send to:", Margin = new Thickness(0, 8, 0, 2) });
            if (_plugin.Settings.Destinations.Count == 0)
            {
                body.Children.Add(new TextBlock { Text = "(add a destination first)", Opacity = 0.8 });
            }
            else
            {
                foreach (var dest in _plugin.Settings.Destinations)
                {
                    var localDest = dest;
                    var cb = new CheckBox
                    {
                        Content = localDest.Name,
                        IsChecked = preset.TargetDestinationIds.Contains(localDest.Id),
                        Margin = new Thickness(0, 1, 0, 1)
                    };
                    // Copy-on-write: the dispatcher calls .Contains on this list from the data thread.
                    cb.Checked += (s, e) =>
                    {
                        if (!preset.TargetDestinationIds.Contains(localDest.Id))
                            preset.TargetDestinationIds =
                                new List<string>(preset.TargetDestinationIds) { localDest.Id };
                        Persist();
                        refreshWarnings();
                    };
                    cb.Unchecked += (s, e) =>
                    {
                        preset.TargetDestinationIds =
                            preset.TargetDestinationIds.Where(id => id != localDest.Id).ToList();
                        Persist();
                        refreshWarnings();
                    };
                    body.Children.Add(cb);
                }
            }

            // In-panel button binding
            body.Children.Add(BuildBindingControl(idx));

            // Send test + Remove
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var testBtn = new SHButtonPrimary { Content = "Send test", Margin = new Thickness(0, 0, 8, 0) };
            testBtn.Click += (s, e) => SendPresetTest(preset);
            btnRow.Children.Add(testBtn);
            var removeBtn = new SHButtonSecondary { Content = "Remove" };
            removeBtn.Click += (s, e) => RemovePreset(preset);
            btnRow.Children.Add(removeBtn);
            body.Children.Add(btnRow);

            // Set initial warning state.
            refreshWarnings();

            // --- Fast collapsible section (header + body) replacing the slow SHExpander ---
            var section = MakeFastExpander(headerSp, body, _expanded.Contains(idx), open =>
            {
                if (open) _expanded.Add(idx); else _expanded.Remove(idx);
            });
            Grid.SetColumn(section, 1);
            grid.Children.Add(section);

            // --- Col 0: Enabled toggle (always visible, outside the expander header) ---
            var enabled = new SHToggleCheckbox
            {
                IsChecked = preset.Enabled,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 6, 0)
            };
            enabled.Checked += (s, e) => { preset.Enabled = true; Persist(); };
            enabled.Unchecked += (s, e) => { preset.Enabled = false; Persist(); };
            Grid.SetColumn(enabled, 0);
            grid.Children.Add(enabled);

            // --- Col 2/3: reorder buttons ---
            int pos = _plugin.Settings.Presets.IndexOf(preset);
            int count = _plugin.Settings.Presets.Count;

            var up = MakeReorderArrow("↑", "Move up", pos > 0, () => MovePreset(preset, -1));
            var down = MakeReorderArrow("↓", "Move down", pos < count - 1, () => MovePreset(preset, +1));
            Grid.SetColumn(up, 2);
            Grid.SetColumn(down, 3);
            grid.Children.Add(up);
            grid.Children.Add(down);

            return grid;
        }

        private UIElement BuildBindingControl(int idx)
        {
            var holder = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            holder.Children.Add(new TextBlock { Text = "Bind button", Margin = new Thickness(0, 0, 0, 2) });
            try
            {
                var editor = new SimHub.Plugins.UI.ControlsEditor
                {
                    ActionName = _plugin.ActionPrefix + ".SendMessage" + idx,
                    FriendlyName = "Send message " + idx
                };
                holder.Children.Add(editor);
            }
            catch
            {
                holder.Children.Add(new TextBlock
                {
                    Text = "Bind action '" + _plugin.ActionPrefix + ".SendMessage" + idx + "' under SimHub > Controls & Events.",
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.8
                });
            }
            return holder;
        }

        private void SendPresetTest(Preset preset)
        {
            if (_plugin?.Dispatcher == null || _plugin.Settings == null)
                return;
            var text = string.IsNullOrWhiteSpace(preset.Text) ? "Race Notifier test" : preset.Text;
            foreach (var dest in _plugin.Settings.Destinations)
            {
                if (preset.TargetDestinationIds.Contains(dest.Id))
                    _plugin.Dispatcher.SendTest(dest, text);
            }
        }
    }
}
