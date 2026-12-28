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
                try { _dialogService.ShowInfoDialog(item.Name + Environment.NewLine + SyncItem(item)); }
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
                entity.ChangeState();
                DataService.SaveChanges();
            }
            catch (Exception exception)
            {
                _dialogService.ShowErrorDialog(exception.Message);
            }
        }

        private string SyncItem(TEntity item)
        {
            var app = System.Windows.Application.Current;
            var locator = (ViewModelLocator)app.FindResource("ViewModelLocator");
            var peers = locator.BinariesViewModel.Models.Cast<FileSystemEntity>()
                .Concat(locator.PresetsViewModel.Models.Cast<FileSystemEntity>());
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
            else _dialogService.ShowInfoDialog(report);
        }

        private void DisableAll()
        {
            try
            {
                DataService.DisableAll(SettingsService.CurrentGame);
            }
            catch (Exception exception)
            {
                _dialogService.ShowErrorDialog(exception.Message);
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
