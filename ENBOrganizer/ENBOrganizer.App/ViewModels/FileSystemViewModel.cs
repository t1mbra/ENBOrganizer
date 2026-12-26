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

        public ICommand SyncAllCommand { get; private set; }
        public ICommand SyncCommand { get; set; }
        public ICommand ViewFilesCommand { get; set; }
        public ICommand ChangeStateCommand { get; set; }
        public ICommand DisableAllCommand { get; set; }
        public ICommand EditCommand { get; set; }

        public FileSystemViewModel(DataService<TEntity> dataService) : base(dataService)
        {
            SyncAllCommand = new RelayCommand(SyncAll, () => SettingsService.CurrentGame != null &&
                SettingsService.CurrentGame.ExecutableExists && Models.Any(item => item.IsEnabled));
            SyncCommand = new RelayCommand<TEntity>(item => {
                try { item.Sync(); _dialogService.ShowInfoDialog(item.Name + " synced."); }
                catch (Exception ex) { _dialogService.ShowErrorDialog(ex.Message); }
            }, item => item != null && item.IsEnabled);
            ViewFilesCommand = new RelayCommand<TEntity>(entity => Process.Start(entity.Directory.FullName));
            ChangeStateCommand = new RelayCommand<TEntity>(OnStateChanged);
            DisableAllCommand = new RelayCommand(DisableAll, CanDisableAll);
            EditCommand = new RelayCommand<TEntity>(item => {
                if (item.IsEnabled) _dialogService.ShowInfoDialog("Disable this item before editing.");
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
                entity.ChangeState();
                DataService.SaveChanges();
            }
            catch (Exception exception)
            {
                _dialogService.ShowErrorDialog("An error occured." + Environment.NewLine + exception.Message);
            }
        }

        private void SyncAll()
        {
            var game = SettingsService.CurrentGame;
            if (game == null || !game.ExecutableExists) return;
            var active = Models.Where(item => item.IsEnabled && game.Equals(item.Game)).ToArray();
            var errors = new System.Collections.Generic.List<string>();
            foreach (var item in active)
            {
                try { item.Sync(); }
                catch (Exception ex) { errors.Add(item.Name + ": " + ex.Message); }
            }
            var summary = String.Format("Synced {0} of {1} active items.", active.Length - errors.Count, active.Length);
            if (errors.Count == 0) _dialogService.ShowInfoDialog(summary);
            else _dialogService.ShowErrorDialog(summary + Environment.NewLine + String.Join(Environment.NewLine, errors));
        }

        private void DisableAll()
        {
            try
            {
                DataService.DisableAll(SettingsService.CurrentGame);
            }
            catch (Exception exception)
            {
                _dialogService.ShowErrorDialog("An error occured." + Environment.NewLine + exception.Message);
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
