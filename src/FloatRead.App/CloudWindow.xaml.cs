namespace FloatRead.App;

public partial class CloudWindow : Window
{
    private readonly ReaderViewModel _vm;
    private CloudShelf Shelf => _vm.Cloud;

    public CloudWindow(ReaderViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        Shelf.Changed += Display;
        Closed += (_, _) => Shelf.Changed -= Display;
        Loaded += async (_, _) => await Shelf.Refresh();
        Display();
    }

    private void Display()
    {
        bool paired = Shelf.Address.Length > 0;
        Code.Visibility = paired ? Visibility.Collapsed : Visibility.Visible;
        Link.Content = paired ? "断开" : "配对";
        Info.Text = paired ? Shelf.Address + "   " + Shelf.Status :
            "粘贴服务器 pair.txt 的完整内容。配对后会从最近 100 条记录中自动上传可用的书和进度。\n" + Shelf.Status;
        var id = (Books.SelectedItem as CloudBook)?.Id;
        var rows = Shelf.Rows;
        Books.ItemsSource = rows;
        Books.SelectedItem = rows.FirstOrDefault(row => row.Id == id) ?? rows.FirstOrDefault();
        Refresh.IsEnabled = paired;
        Read.IsEnabled = rows.Length > 0;
    }

    private async void Pair(object sender, RoutedEventArgs e)
    {
        if (Shelf.Address.Length == 0)
        {
            await Shelf.Refresh(Code.Password.Trim());
            if (Shelf.Address.Length > 0) Code.Clear();
        }
        else
        {
            try { Shelf.Disconnect(); }
            catch (Exception ex) { Info.Text = ex.Message; }
        }
    }

    private async void Sync(object sender, RoutedEventArgs e) => await Shelf.Refresh();

    private async void OpenBook(object sender, RoutedEventArgs e)
    {
        if (Books.SelectedItem is not CloudBook item) return;
        try
        {
            Read.IsEnabled = false;
            Info.Text = "正在打开…";
            if (_vm.BookId == item.Id) { await Shelf.Refresh(); if (IsVisible) Close(); return; }
            var path = await Shelf.Download(item);
            if (!IsVisible) return;
            await _vm.OpenAsync(path);
            if (IsVisible && _vm.BookId == item.Id) Close();
        }
        catch (Exception) { Info.Text = "打开失败，请检查网络和书籍文件。"; }
        finally { Read.IsEnabled = true; }
    }
}
