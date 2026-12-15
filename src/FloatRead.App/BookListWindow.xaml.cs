namespace FloatRead.App;

public partial class BookListWindow : Window
{
    public event Action<int>? Selected;

    public BookListWindow(string title, IReadOnlyList<string> labels, int current)
    {
        InitializeComponent();
        Heading.Text = Title = title;
        Entries.ItemsSource = labels;
        Entries.SelectedIndex = current;
        Count.Text = labels.Count == 0 ? "暂无阅读记录" : $"共 {labels.Count} 项";
        Entries.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source &&
                ItemsControl.ContainerFromElement(Entries, source) is ListBoxItem)
                Accept(this, e);
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Loaded += (_, _) =>
        {
            Entries.Focus();
            if (Entries.SelectedItem != null) Entries.ScrollIntoView(Entries.SelectedItem);
        };
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void Accept(object sender, RoutedEventArgs e)
    {
        int index = Entries.SelectedIndex;
        if (index < 0) return;
        Close();
        Selected?.Invoke(index);
    }
}
