using ENBOrganizer.Domain.Entities;
using ENBOrganizer.Domain.Services;
using ENBOrganizer.Util;
using GalaSoft.MvvmLight.CommandWpf;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Input;

namespace ENBOrganizer.App.ViewModels
{
    public abstract class FileSystemViewModel<TEntity> : PageViewModelBase<TEntity> where TEntity : FileSystemEntity
    {
        protected new FileSystemService<TEntity> DataService { get { return (FileSystemService<TEntity>)base.DataService; } }
        protected abstract string DialogHostName { get; }

        public ICommand RemoveEntryCommand { get; private set; }
        public ICommand SyncAllCommand { get; private set; }
        public ICommand SyncCommand { get; set; }
        public ICommand ViewFilesCommand { get; set; }
        public ICommand ChangeStateCommand { get; set; }
        public ICommand DisableAllCommand { get; set; }
        public ICommand EditCommand { get; set; }

        public FileSystemViewModel(DataService<TEntity> dataService) : base(dataService)
        {
            RemoveEntryCommand = new RelayCommand<TEntity>(item => Remove(item,true));
            DeleteCommand = new RelayCommand<TEntity>(item => Remove(item,false));
            SyncAllCommand = new RelayCommand(SyncAll, () => SettingsService.CurrentGame != null &&
                SettingsService.CurrentGame.ExecutableExists && Models.Any(item => item.IsEnabled));
            SyncCommand = new RelayCommand<TEntity>(item => {
                try {
                    var result=SyncItem(item);
                    if (item.FolderMissing) _dialogService.ShowWarningDialog(item.Name+" · "+result);
                    else _dialogService.ShowInfoDialog(item.Name + Environment.NewLine + result);
                }
                catch (Exception ex) { _dialogService.ShowErrorDialog(ex.Message); }
            }, item => item != null && item.IsEnabled);
            ViewFilesCommand = new RelayCommand<TEntity>(entity => Process.Start(entity.Directory.FullName));
            ChangeStateCommand = new RelayCommand<TEntity>(OnStateChanged);
            DisableAllCommand = new RelayCommand(DisableAll, CanDisableAll);
            EditCommand = new RelayCommand<TEntity>(item => {
                if (item.IsEnabled) _dialogService.ShowWarningDialog("Disable this item before editing.");
                else Edit(item);
            });

            SettingsService.PropertyChanged += Default_PropertyChanged;
        }

        protected abstract void Edit(TEntity entity);

        private bool CanDisableAll()
        {
            return Models.Any(m => m.IsEnabled);
        }

        protected override bool CanAdd()
        {
            return SettingsService.CurrentGame != null;
        }

        private void OnStateChanged(TEntity entity)
        {
            try
            {
                entity.RefreshFolder();
                if (entity.IsEnabled) { DisableOne(entity); return; }
                if (entity.FolderMissing) { _dialogService.ShowWarningDialog("Folder missing. Use More actions > Remove from list."); return; }
                entity.ChangeState();
                DataService.SaveChanges();
            }
            catch (Exception exception)
            {
                _dialogService.ShowErrorDialog(exception.Message);
            }
        }

        private System.Collections.Generic.IEnumerable<FileSystemEntity> ActiveItems()
        {
            var locator=(ViewModelLocator)System.Windows.Application.Current.FindResource("ViewModelLocator");
            return locator.BinariesViewModel.Models.Cast<FileSystemEntity>()
                .Concat(locator.PresetsViewModel.Models.Cast<FileSystemEntity>());
        }

        static bool Confirm(string message)
        {
            return System.Windows.MessageBox.Show(System.Windows.Application.Current.MainWindow,message,"Review changes",
                System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Warning,
                System.Windows.MessageBoxResult.No)==System.Windows.MessageBoxResult.Yes;
        }

        private bool DisableOne(TEntity item)
        {
            string note;
            Action restore;
            if (!ENBOrganizer.Domain.Deployment.DisableWithBackup(item,ActiveItems(),out restore,out note)) return false;
            item.IsEnabled=false;
            try { DataService.SaveChanges(); }
            catch { item.IsEnabled=true; ENBOrganizer.Domain.Deployment.Reconcile(item.Game,new[]{item}); throw; }
            if (restore!=null) {
                string message=item.Name+" disabled."+(note==null?" Backup saved.":" "+note);
                NoticeBar.Show(message,note==null?NoticeKind.Info:NoticeKind.Warning,null,()=>{
                    if (item.IsEnabled || !Models.Any(x=>ReferenceEquals(x,item)))
                        throw new InvalidOperationException("The selected game or item changed.");
                    restore();
                    item.IsEnabled=true;
                    DataService.SaveChanges();
                    _dialogService.ShowInfoDialog(item.Name+" restored.");
                });
            } else _dialogService.ShowInfoDialog(item.Name+" disabled.");
            return true;
        }

        private void Remove(TEntity item,bool listOnly)
        {
            try {
                item.RefreshFolder();
                bool managed=ENBOrganizer.Domain.Deployment.IsManaged(item);
                if (managed && listOnly) {
                    _dialogService.ShowWarningDialog("Disable this managed item first to restore the game files.");
                    return;
                }
                if (listOnly || (item.FolderMissing && !managed) || (item.IsEnabled && !managed)) {
                    if (!Confirm("Remove "+item.Name+" from the list only? Game and library files will stay in place.")) return;
                    DataService.RemoveEntry(item);
                    _dialogService.ShowWarningDialog("Entry removed. Game files were not changed.");
                    return;
                }
                if (!Confirm((managed?"Disable and restore tracked game files, then delete ":"Delete ")+item.Name+" from the library?")) return;
                if (managed && !DisableOne(item)) return;
                DataService.Delete(item);
            } catch (Exception ex) { _dialogService.ShowErrorDialog(ex.Message); }
        }

        private string SyncItem(TEntity item)
        {
            item.RefreshFolder();
            var app=System.Windows.Application.Current;
            var peers=ActiveItems();
            return ENBOrganizer.Domain.Deployment.SyncFiles(item, peers, message =>
                System.Windows.MessageBox.Show(app.MainWindow, message, "Review library changes",
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning,
                    System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes);
        }

        private void SyncAll()
        {
            var game = SettingsService.CurrentGame;
            if (game == null || !game.ExecutableExists) return;
            var results = new System.Collections.Generic.List<string>();
            foreach (var item in Models.Where(x => x.IsEnabled && game.Equals(x.Game)).ToArray())
            {
                try { results.Add(item.Name + " · " + SyncItem(item)); }
                catch (Exception ex) { results.Add(item.Name + " · Failed: " + ex.Message); }
            }
            var report = String.Join(Environment.NewLine, results);
            if (results.Any(x => x.Contains(" · Failed: "))) _dialogService.ShowErrorDialog(report);
            else if (results.Any(x => x.Contains("Library folder missing"))) _dialogService.ShowWarningDialog(report);
            else _dialogService.ShowInfoDialog(report);
        }

        private void DisableAll()
        {
            foreach(var item in Models.Where(x=>x.IsEnabled).ToArray()) {
                try { DisableOne(item); }
                catch(Exception ex) { _dialogService.ShowErrorDialog(item.Name+" · "+ex.Message); }
            }
        }

        private void Default_PropertyChanged(object sender, PropertyChangedEventArgs eventArgs)
        {
            if (eventArgs.PropertyName == "CurrentGame")
                PopulateModels();
        }

        protected override void PopulateModels()
        {
            Models.Clear();
            var items = DataService.GetByGame(SettingsService.CurrentGame);
            try { ENBOrganizer.Domain.Deployment.Reconcile(SettingsService.CurrentGame,items); }
            catch (Exception ex) { _dialogService.ShowErrorDialog(ex.Message); }
            Models.AddAll(items);
        }
    }
}
