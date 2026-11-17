namespace ZigVS.Command
{
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.Linq;
    using System.Windows;
    using System.Windows.Controls;
    using ZigVS.CoreCompatibility.Build;

#nullable enable

    internal sealed class ConfigurationManagerDialog : Microsoft.VisualStudio.PlatformUI.DialogWindow
    {
        static readonly string[] s_Architectures = { "x86_64", "x86", "aarch64", "arm", "thumb", "riscv64", "riscv32", "wasm32", "wasm64", "powerpc64le", "loongarch64", "mips", "native" };
        static readonly string[] s_OperatingSystems = { "windows", "linux", "macos", "ios", "freebsd", "netbsd", "openbsd", "wasi", "uefi", "freestanding" };
        static readonly string[] s_Abis = { "", "gnu", "musl", "msvc", "none", "android", "eabi", "eabihf", "gnueabihf" };

        readonly Dictionary<string, CheckBox> m_ConfigurationCheckBoxes = new Dictionary<string, CheckBox>();
        readonly ObservableCollection<string> m_Platforms;
        readonly ComboBox m_ActiveConfigurationComboBox = new ComboBox { MinWidth = 160 };
        readonly ComboBox m_ActivePlatformComboBox = new ComboBox { MinWidth = 160 };
        readonly ListBox m_PlatformListBox = new ListBox { MinHeight = 140 };
        readonly ComboBox m_ArchitectureComboBox = new ComboBox { IsEditable = true, MinWidth = 90 };
        readonly ComboBox m_OperatingSystemComboBox = new ComboBox { IsEditable = true, MinWidth = 90 };
        readonly ComboBox m_AbiComboBox = new ComboBox { IsEditable = true, MinWidth = 70 };
        readonly Button m_AddPlatformButton = new Button { Content = "_Add", MinWidth = 60, Margin = new Thickness(6, 0, 0, 0) };
        readonly Button m_RemovePlatformButton = new Button { Content = "_Remove", MinWidth = 60 };
        readonly Button m_OkButton = new Button { Content = "OK", MinWidth = 75, IsDefault = true };
        readonly Button m_CancelButton = new Button { Content = "Cancel", MinWidth = 75, IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };

        internal ConfigurationManagerDialog(FolderModeConfigurationSet i_FolderModeConfigurationSet)
        {
            Title = "Configuration Manager";
            Width = 640;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            HasMinimizeButton = false;
            HasMaximizeButton = false;

            m_Platforms = new ObservableCollection<string>(i_FolderModeConfigurationSet.Platforms);
            m_PlatformListBox.ItemsSource = m_Platforms;
            m_ArchitectureComboBox.ItemsSource = s_Architectures;
            m_ArchitectureComboBox.Text = "x86_64";
            m_OperatingSystemComboBox.ItemsSource = s_OperatingSystems;
            m_OperatingSystemComboBox.Text = "windows";
            m_AbiComboBox.ItemsSource = s_Abis;

            foreach (string l_optimize in FolderModeConfigurationSet.OptimizeModes)
            {
                var l_CheckBox = new CheckBox
                {
                    Content = l_optimize,
                    IsChecked = i_FolderModeConfigurationSet.Configurations.Contains(l_optimize),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                l_CheckBox.Checked += (s, e) => RefreshActiveConfigurations(SelectedActiveConfiguration);
                l_CheckBox.Unchecked += (s, e) => RefreshActiveConfigurations(SelectedActiveConfiguration);
                m_ConfigurationCheckBoxes[l_optimize] = l_CheckBox;
            }

            m_AddPlatformButton.Click += (s, e) => AddPlatform();
            m_RemovePlatformButton.Click += (s, e) => RemovePlatform();
            m_PlatformListBox.SelectionChanged += (s, e) => UpdateButtons();
            m_OkButton.Click += (s, e) => DialogResult = true;

            Content = CreateLayout();

            RefreshActiveConfigurations(i_FolderModeConfigurationSet.ActiveConfiguration);
            RefreshActivePlatforms(i_FolderModeConfigurationSet.ActivePlatform);
        }

        internal FolderModeConfigurationSet Result => new FolderModeConfigurationSet(
            SelectedConfigurations, m_Platforms, SelectedActiveConfiguration, m_ActivePlatformComboBox.SelectedItem as string);

        string? SelectedActiveConfiguration => m_ActiveConfigurationComboBox.SelectedItem as string;

        IEnumerable<string> SelectedConfigurations =>
            FolderModeConfigurationSet.OptimizeModes.Where(m => m_ConfigurationCheckBoxes[m].IsChecked == true).ToArray();

        UIElement CreateLayout()
        {
            var l_Root = new Grid { Margin = new Thickness(12) };
            l_Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            l_Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            l_Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var l_ActiveRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            l_ActiveRow.Children.Add(new Label { Content = "Active configuration:", Target = m_ActiveConfigurationComboBox, VerticalAlignment = VerticalAlignment.Center });
            l_ActiveRow.Children.Add(m_ActiveConfigurationComboBox);
            l_ActiveRow.Children.Add(new Label { Content = "Active platform:", Target = m_ActivePlatformComboBox, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) });
            l_ActiveRow.Children.Add(m_ActivePlatformComboBox);
            Grid.SetRow(l_ActiveRow, 0);
            l_Root.Children.Add(l_ActiveRow);

            var l_Lists = new Grid();
            l_Lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            l_Lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });

            var l_ConfigurationPanel = new StackPanel { Margin = new Thickness(6) };
            foreach (string l_optimize in FolderModeConfigurationSet.OptimizeModes)
            {
                l_ConfigurationPanel.Children.Add(m_ConfigurationCheckBoxes[l_optimize]);
            }

            var l_ConfigurationGroup = new GroupBox { Header = "Configurations (-Doptimize)", Content = l_ConfigurationPanel, Margin = new Thickness(0, 0, 6, 0) };
            Grid.SetColumn(l_ConfigurationGroup, 0);
            l_Lists.Children.Add(l_ConfigurationGroup);

            var l_PlatformGroup = new GroupBox { Header = "Platforms (-Dtarget)", Content = CreatePlatformPanel(), Margin = new Thickness(6, 0, 0, 0) };
            Grid.SetColumn(l_PlatformGroup, 1);
            l_Lists.Children.Add(l_PlatformGroup);

            Grid.SetRow(l_Lists, 1);
            l_Root.Children.Add(l_Lists);

            var l_Buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            l_Buttons.Children.Add(m_OkButton);
            l_Buttons.Children.Add(m_CancelButton);
            Grid.SetRow(l_Buttons, 2);
            l_Root.Children.Add(l_Buttons);

            return l_Root;
        }

        UIElement CreatePlatformPanel()
        {
            var l_Panel = new DockPanel { Margin = new Thickness(6) };

            var l_AddRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            l_AddRow.Children.Add(m_ArchitectureComboBox);
            l_AddRow.Children.Add(new TextBlock { Text = "-", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) });
            l_AddRow.Children.Add(m_OperatingSystemComboBox);
            l_AddRow.Children.Add(new TextBlock { Text = "-", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) });
            l_AddRow.Children.Add(m_AbiComboBox);
            l_AddRow.Children.Add(m_AddPlatformButton);
            DockPanel.SetDock(l_AddRow, Dock.Bottom);
            l_Panel.Children.Add(l_AddRow);

            var l_RemoveRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
            l_RemoveRow.Children.Add(m_RemovePlatformButton);
            DockPanel.SetDock(l_RemoveRow, Dock.Bottom);
            l_Panel.Children.Add(l_RemoveRow);

            l_Panel.Children.Add(m_PlatformListBox);
            return l_Panel;
        }

        string ComposedPlatform()
        {
            string l_architecture = (m_ArchitectureComboBox.Text ?? string.Empty).Trim();
            string l_operatingSystem = (m_OperatingSystemComboBox.Text ?? string.Empty).Trim();
            string l_abi = (m_AbiComboBox.Text ?? string.Empty).Trim();
            return string.Join("-", new[] { l_architecture, l_operatingSystem, l_abi }.Where(p => p.Length > 0));
        }

        void AddPlatform()
        {
            string l_platform = ComposedPlatform();
            if (!FolderModeConfigurationSet.IsValidPlatform(l_platform))
            {
                return;
            }

            if (!m_Platforms.Contains(l_platform))
            {
                m_Platforms.Add(l_platform);
            }

            m_PlatformListBox.SelectedItem = l_platform;
            RefreshActivePlatforms(m_ActivePlatformComboBox.SelectedItem as string ?? l_platform);
        }

        void RemovePlatform()
        {
            if (m_PlatformListBox.SelectedItem is string l_platform)
            {
                int l_index = m_PlatformListBox.SelectedIndex;
                m_Platforms.Remove(l_platform);
                if (m_Platforms.Count > 0)
                {
                    m_PlatformListBox.SelectedIndex = System.Math.Min(l_index, m_Platforms.Count - 1);
                }

                RefreshActivePlatforms(m_ActivePlatformComboBox.SelectedItem as string);
            }
        }

        void RefreshActiveConfigurations(string? i_preferred)
        {
            string[] l_configurations = SelectedConfigurations.ToArray();
            m_ActiveConfigurationComboBox.ItemsSource = l_configurations;
            m_ActiveConfigurationComboBox.SelectedItem = i_preferred != null && l_configurations.Contains(i_preferred)
                ? i_preferred
                : l_configurations.FirstOrDefault();
            UpdateButtons();
        }

        void RefreshActivePlatforms(string? i_preferred)
        {
            string[] l_platforms = m_Platforms.ToArray();
            m_ActivePlatformComboBox.ItemsSource = l_platforms;
            m_ActivePlatformComboBox.SelectedItem = i_preferred != null && l_platforms.Contains(i_preferred)
                ? i_preferred
                : l_platforms.FirstOrDefault();
            UpdateButtons();
        }

        void UpdateButtons()
        {
            m_RemovePlatformButton.IsEnabled = m_PlatformListBox.SelectedItem != null;
            m_OkButton.IsEnabled = SelectedConfigurations.Any() && m_Platforms.Count > 0;
        }
    }
}
