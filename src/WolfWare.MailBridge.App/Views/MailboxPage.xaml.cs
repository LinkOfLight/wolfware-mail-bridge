using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class MailboxPage : Page
{
    private int _suppressionDepth = 1;

    public MailboxPage()
    {
        ViewModel = App.Current.Services.GetRequiredService<MailboxViewModel>();
        Text = App.Current.Text;
        InitializeComponent();
    }

    public MailboxViewModel ViewModel { get; }

    public UiText Text { get; }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.InitializeAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ViewModel.ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Mailbox_FoldersErrTitle"), HumanErrorMapper.Map(ex));
        }
        finally
        {
            _suppressionDepth = Math.Max(0, _suppressionDepth - 1);
        }
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs e)
    {
        Bindings.StopTracking();
    }

    private async void OnAccountSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressionDepth > 0 || AccountCombo.SelectedItem is not MailAccount selected)
        {
            return;
        }

        _suppressionDepth++;
        try
        {
            ViewModel.SelectedAccount = selected;
            await ViewModel.LoadFoldersAndMessagesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ViewModel.ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Mailbox_FoldersErrTitle"), HumanErrorMapper.Map(ex));
        }
        finally
        {
            _suppressionDepth--;
        }
    }

    private async void OnFolderSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressionDepth > 0 || FolderCombo.SelectedItem is not MailboxFolderOption selected)
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
            ViewModel.SelectedFolder = selected;
            ViewModel.CurrentPage = 1;
            await ViewModel.LoadMessagesAsync();
        });
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(ViewModel.LoadMessagesAsync);

    private async void OnSearchClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(async () =>
        {
            ViewModel.CurrentPage = 1;
            await ViewModel.LoadMessagesAsync();
        });

    private async void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || ViewModel.IsBusy)
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
            ViewModel.CurrentPage = 1;
            await ViewModel.LoadMessagesAsync();
        });
    }

    private void OnNewDraftClick(object sender, RoutedEventArgs e) => ViewModel.StartNewDraft();

    private void OnClearRamClick(object sender, RoutedEventArgs e) => ViewModel.ClearRamState();

    private async void OnMessageItemClick(object sender, ItemClickEventArgs e)
    {
        if (!ViewModel.IsBusy && e.ClickedItem is MailboxMessageItem item)
        {
            await RunSafeAsync(() => ViewModel.OpenMessageAsync(item));
        }
    }

    private async void OnPreviousPageClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(ViewModel.GoToPreviousPageAsync);

    private async void OnNextPageClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(ViewModel.GoToNextPageAsync);

    private async void OnToggleReadClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(ViewModel.ToggleSelectedReadAsync);

    private async void OnTrashEmailClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(ViewModel.TrashSelectedEmailAsync);

    private async void OnDownloadAttachmentClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsBusy && (sender as FrameworkElement)?.Tag is AttachmentInfoDto attachment)
        {
            await RunSafeAsync(() => ViewModel.DownloadAttachmentAsync(attachment));
        }
    }

    private async void OnSaveDraftClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(ViewModel.SaveDraftAsync);

    private async void OnSendDraftClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.DraftEditor.HasRecipients)
        {
            ViewModel.ShowStatus(
                InfoBarSeverity.Warning,
                AppLocalization.Get("Mailbox_DraftNoRecipientTitle"),
                AppLocalization.Get("Mailbox_DraftNoRecipientMsg"));
            return;
        }

        await RunSafeAsync(async () =>
        {
            ContentDialog confirm = new()
            {
                Title = AppLocalization.Get("Mailbox_SendConfirmTitle"),
                Content = AppLocalization.Format("Mailbox_SendConfirmBody", ViewModel.DraftEditor.To, ViewModel.DraftEditor.Subject),
                PrimaryButtonText = AppLocalization.Get("Mailbox_SendConfirmBtn"),
                CloseButtonText = AppLocalization.Get("Accounts_Cancel"),
                DefaultButton = ContentDialogButton.Primary,
            };

            if (await App.Current.Dialogs.TryShowAsync(confirm, XamlRoot) == ContentDialogResult.Primary)
            {
                await ViewModel.SendDraftNowAsync();
            }
        });
    }

    private async void OnDeleteDraftClick(object sender, RoutedEventArgs e)
    {
        await RunSafeAsync(async () =>
        {
            ContentDialog confirm = new()
            {
                Title = AppLocalization.Get("Mailbox_DeleteDraftConfirmTitle"),
                Content = AppLocalization.Get("Mailbox_DeleteDraftConfirmBody"),
                PrimaryButtonText = AppLocalization.Get("Mailbox_DeleteDraft"),
                CloseButtonText = AppLocalization.Get("Accounts_Cancel"),
                DefaultButton = ContentDialogButton.Close,
            };

            if (await App.Current.Dialogs.TryShowAsync(confirm, XamlRoot) == ContentDialogResult.Primary)
            {
                await ViewModel.DeleteCurrentDraftAsync();
            }
        });
    }

    private async Task RunSafeAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ViewModel.ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Mailbox_MessagesErrTitle"), HumanErrorMapper.Map(ex));
        }
    }
}
