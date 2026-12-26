using ENBOrganizer.App.Messages;
using ENBOrganizer.Domain;
using ENBOrganizer.Domain.Entities;
using ENBOrganizer.Domain.Services;
using ENBOrganizer.Util;
using GalaSoft.MvvmLight;
using GalaSoft.MvvmLight.CommandWpf;
using GalaSoft.MvvmLight.Ioc;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace ENBOrganizer.App.ViewModels
{
    public interface IReorderable { void MoveRow(int from, int to); }

    public abstract class PageViewModelBase<TEntity> : ViewModelBase, IPageViewModel, IReorderable where TEntity : EntityBase
    {
        protected virtual DataService<TEntity> DataService { get; set; }
        protected readonly DialogService _dialogService;
        protected abstract DialogName DialogName { get; }
        
        public ObservableCollection<TEntity> Models { get; set; }
        public SettingsService SettingsService { get; set; }
        public ICommand OpenAddDialogCommand { get; set; }
        public ICommand DeleteCommand { get; set; }

        public PageViewModelBase(DataService<TEntity> dataService)
            : this(dataService, SimpleIoc.Default.GetInstance<DialogService>(), SimpleIoc.Default.GetInstance<SettingsService>()) { }
        
        public PageViewModelBase(DataService<TEntity> dataService, DialogService dialogService, SettingsService settingsService)
        {
            DataService = dataService;
            DataService.ItemsChanged += _dataService_ItemsChanged;

            _dialogService = dialogService;
            SettingsService = settingsService;

            OpenAddDialogCommand = new RelayCommand(() => _dialogService.ShowDialog(DialogName), CanAdd);
            DeleteCommand = new RelayCommand<TEntity>(entity => {
                try { DataService.Delete(entity); }
                catch (System.Exception ex) { _dialogService.ShowErrorDialog(ex.Message); }
            });

            Models = new ObservableCollection<TEntity>();

            PopulateModels();
        }

        public void MoveRow(int from, int to)
        {
            if (from == to || from < 0 || to < 0 || from >= Models.Count || to >= Models.Count) return;
            var all = DataService.Items;
            var slots = Models.Select(item => all.FindIndex(saved => ReferenceEquals(saved,item))).ToArray();
            if (slots.Any(index => index < 0) || slots.Distinct().Count() != slots.Length)
                throw new System.InvalidOperationException("The list changed. Reopen this page before reordering.");
            var before = new List<TEntity>(all);
            var ordered = new List<TEntity>(Models);
            ordered.RemoveAt(from);
            ordered.Insert(to,Models[from]);
            System.Array.Sort(slots);
            for (int i=0; i<slots.Length; i++) all[slots[i]] = ordered[i];
            try { DataService.SaveChanges(); }
            catch { all.Clear(); all.AddRange(before); throw; }
            Models.Move(from,to);
        }

        protected abstract bool CanAdd();

        protected virtual void PopulateModels()
        {
            Models.Clear();
            Models.AddAll(DataService.Items);
        }

        protected virtual void _dataService_ItemsChanged(object sender, RepositoryChangedEventArgs eventArgs)
        {
            TEntity entity = eventArgs.Entity as TEntity;

            if (eventArgs.RepositoryActionType == RepositoryActionType.Added)
                Models.Add(entity);
            else
                Models.Remove(entity);
        }
    }
}
