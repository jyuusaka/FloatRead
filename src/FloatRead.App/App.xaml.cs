namespace FloatRead.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var root = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"))
                ? Path.Combine(AppContext.BaseDirectory, "Data")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FloatRead");
            var vm = new ReaderViewModel(new LocalStore(root));
            var window = new MainWindow(vm, e.Args.FirstOrDefault());
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动浮阅失败，请检查数据目录是否可写。\n" + ex.Message, "浮阅", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
