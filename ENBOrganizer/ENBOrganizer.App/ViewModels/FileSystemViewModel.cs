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
                    bool missing=item.FolderMissing;
                    bool warning=missing || HasSkipped(result);
                    NoticeBar.Show(missing?"Library folder missing":warning?"Sync finished with skips":"Sync complete",
                        warning?NoticeKind.Warning:NoticeKind.Info,detail:item.Name+Environment.NewLine+result);
                }
                catch (Exception ex) { NoticeBar.Show("Sync failed",NoticeKind.Error,detail:ex.Message); }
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

        static bool HasSkipped(string result)
        {
            return !result.Contains("Missing: 0 · Shared or overridden: 0") || result.Contains("Incomplete");
        }

        private bool DisableOne(TEntity item, bool notify=true)
        {
            string note;
            Action restore;
            if (!ENBOrganizer.Domain.Deployment.DisableWithBackup(item,ActiveItems(),out restore,out note)) return false;
            item.IsEnabled=false;
            try { DataService.SaveChanges(); }
            catch { item.IsEnabled=true; ENBOrganizer.Domain.Deployment.Reconcile(item.Game,new[]{item}); throw; }
            if (!notify) return true;
            if (restore!=null) {
                string message=item.Name+" disabled."+(note==null?" Backup saved.":" "+note);
                NoticeBar.Show(note==null?"Item disabled":"Some files kept",note==null?NoticeKind.Info:NoticeKind.Warning,null,()=>{
                    if (item.IsEnabled || !Models.Any(x=>ReferenceEquals(x,item)))
                        throw new InvalidOperationException("The selected game or item changed.");
                    restore();
                    item.IsEnabled=true;
                    DataService.SaveChanges();
                    _dialogService.ShowInfoDialog(item.Name+" restored.");
                },message);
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
                listOnly=listOnly || item.FolderMissing || (item.IsEnabled && !managed);
                if (managed && !DisableOne(item,false)) return;
                string saved;
                var undo=DataService.RemoveRecoverable(item,listOnly,out saved);
                NoticeBar.Show(listOnly?"Removed from list":"Item removed",NoticeKind.Info,null,()=>{
                    undo();
                    PopulateModels();
                    _dialogService.ShowInfoDialog("Entry restored.");
                },item.Name+Environment.NewLine+(saved==null?"Game and library files kept.":"Recovery folder: "+saved));
            } catch (Exception ex) { _dialogService.ShowErrorDialog(ex.Message); }
        }

        private string SyncItem(TEntity item)
        {
            item.RefreshFolder();
            return ENBOrganizer.Domain.Deployment.SyncFiles(item,ActiveItems());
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
            int failed=results.Count(x=>x.Contains(" · Failed: "));
            bool warning=results.Any(HasSkipped);
            NoticeBar.Show(failed>0?"Sync failed for "+failed+" of "+results.Count:warning?"Sync finished with skips":"Sync complete",
                failed>0?NoticeKind.Error:warning?NoticeKind.Warning:NoticeKind.Info,detail:report);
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
