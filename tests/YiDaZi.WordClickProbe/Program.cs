using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using YiDaZi.Services;

namespace YiDaZi.WordClickProbe;

internal static class Program
{
    private static int Main()
    {
        var result = 1;
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(dispatcher));
            var testTask = RunTestAsync();
            var frame = new DispatcherFrame();
            _ = testTask.ContinueWith(
                _ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)),
                TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            result = testTask.GetAwaiter().GetResult();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    private static async Task<int> RunTestAsync()
    {
        var app = new App();
        app.InitializeComponent();
        var services = new AppServices();
        typeof(App).GetProperty(nameof(App.Services))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(app, [services]);

        var card = new FloatingTranslationWindow(
            services,
            "Hello original context.",
            "en");
        var content = (FrameworkElement)card.Content;
        content.Measure(new Size(540, 460));
        content.Arrange(new Rect(0, 0, 540, 460));
        content.UpdateLayout();

        var providerText = (TextBlock)card.FindName("LookupProviderText");
        var resultText = (TextBlock)card.FindName("LookupResultText");
        var wordText = (TextBlock)card.FindName("LookupWordText");

        var originalRichTextBox = (RichTextBox)card.FindName("OriginalTextBox");
        var originalLink = FindWordLink(originalRichTextBox, "Hello");
        if (originalLink is null)
        {
            Console.Error.WriteLine("FAIL clickable original word not found");
            return 1;
        }

        originalLink.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, originalLink));
        await WaitForLookupAsync(() => providerText.Text.Length > 0);
        if (!providerText.Text.Contains("离线词典", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(resultText.Text))
        {
            Console.Error.WriteLine("FAIL original word lookup");
            return 1;
        }

        Console.WriteLine($"Original provider: {providerText.Text}");
        Console.WriteLine($"Original result: {resultText.Text}");

        const string translated = "Hello translation context.";
        SetPrivateField(card, "_translation", translated);
        SetPrivateField(card, "_currentTargetLanguage", "en");
        var richTextBox = (RichTextBox)card.FindName("TranslatedTextBox");
        var renderMethod = typeof(FloatingTranslationWindow).GetMethod(
            "RenderInteractiveText",
            BindingFlags.Instance | BindingFlags.NonPublic);
        renderMethod?.Invoke(card, [richTextBox, translated, "en"]);
        content.UpdateLayout();

        providerText.Text = string.Empty;
        resultText.Text = string.Empty;
        var translationLink = FindWordLink(richTextBox, "translation");
        if (translationLink is null)
        {
            Console.Error.WriteLine("FAIL clickable translation word not found");
            return 1;
        }

        translationLink.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, translationLink));
        await WaitForLookupAsync(() => providerText.Text.Length > 0);

        Console.WriteLine($"Word: {wordText.Text}");
        Console.WriteLine($"Provider: {providerText.Text}");
        Console.WriteLine($"Result: {resultText.Text}");
        if (!providerText.Text.Contains("离线词典", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(resultText.Text) ||
            resultText.Text.StartsWith("正在查询", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("FAIL word click did not resolve through local dictionary");
            return 1;
        }

        Console.WriteLine("PASS exact word click through FloatingTranslationWindow");
        card.Close();
        app.Shutdown();
        Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        return 0;
    }

    private static Hyperlink? FindWordLink(RichTextBox richTextBox, string word)
    {
        return richTextBox.Document.Blocks
            .OfType<Paragraph>()
            .SelectMany(paragraph => paragraph.Inlines.OfType<Hyperlink>())
            .FirstOrDefault(link =>
                string.Equals(link.Tag as string, word, StringComparison.Ordinal));
    }

    private static async Task WaitForLookupAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
        {
            await Task.Delay(20);
        }
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        target.GetType()
            .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(target, value);
    }
}
