using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Parley.App;

/// Одна копия Parley: повторный запуск передаёт свои аргументы первой копии и закрывается.
/// Без аргументов — открыть окно; «--calls» — открыть «Звонки»; «--toggle» — включить или выключить перевод.
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Velopack: установка, удаление и обновление вызывают Parley.exe с особыми аргументами — обработать первым делом.
        Velopack.VelopackApp.Build().Run();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        var instance = AppInstance.FindOrRegisterForKey("Parley");
        if (!instance.IsCurrent)
        {
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // Передать, не дожидаясь в потоке интерфейса: RedirectActivationToAsync блокирует STA.
            var done = new ManualResetEvent(false);
            Task.Run(async () =>
            {
                await instance.RedirectActivationToAsync(activation);
                done.Set();
            });
            done.WaitOne(TimeSpan.FromSeconds(5));
            return 0;
        }
        Application.Start(_ignored =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
        return 0;
    }
}
