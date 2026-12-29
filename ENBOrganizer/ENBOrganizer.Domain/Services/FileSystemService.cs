using ENBOrganizer.Domain.Entities;
using ENBOrganizer.Domain.Exceptions;
using ENBOrganizer.Util.IO;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace ENBOrganizer.Domain.Services
{
    public class FileSystemService<TEntity> : DataService<TEntity> where TEntity : FileSystemEntity
    {
        protected readonly MasterListService _masterListService;

        public FileSystemService(MasterListService masterListService)
        {
            _masterListService = masterListService;
        }

        public void Import(TEntity entity, string sourcePath)
        {
            try
            {
                Add(entity);

                DirectoryInfo sourceDirectory = new DirectoryInfo(sourcePath);

                if (sourceDirectory.Exists)
                    sourceDirectory.CopyTo(entity.Directory.FullName);
                else
                    ZipFile.ExtractToDirectory(sourcePath, entity.Directory.FullName);

                _masterListService.CreateMasterListItems(entity.Directory);
            }
            catch (DuplicateEntityException)
            {
                throw;
            }
            catch (Exception)
            {
                Delete(entity);

                throw;
            }
        }

        // A reversible removal keeps the folder on its original volume.
        public Action RemoveRecoverable(TEntity item,bool listOnly,out string location)
        {
            if (Deployment.IsManaged(item)) throw new IOException("Disable this item first.");
            int index=Items.FindIndex(x=>ReferenceEquals(x,item));
            if (index<0) throw new IOException("Library changed. Refresh the list.");
            string source=item.Directory.FullName;
            string saved=null;
            if (!listOnly && Directory.Exists(source)) {
                if (item.IsEnabled || item.Name!=Path.GetFileName(source) || item.Name=="." || item.Name=="..")
                    throw new IOException("Unsafe library path.");
                string game=item.Game.ExecutableDirectory.FullName.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                string path=source.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                if (path.StartsWith(game,StringComparison.OrdinalIgnoreCase) || game.StartsWith(path,StringComparison.OrdinalIgnoreCase) ||
                    (File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("The library must be separate from the game.");
                saved=Path.Combine(Path.GetDirectoryName(source),".removed-"+Guid.NewGuid().ToString("N"));
                Directory.Move(source,saved);
            }
            try { RemoveEntry(item); }
            catch {
                if(saved!=null && !Directory.Exists(source)) Directory.Move(saved,source);
                throw;
            }
            location=saved;
            return ()=>{
                if (Items.Contains(item) || (saved!=null && Directory.Exists(source))) throw new IOException("Item already exists.");
                if (saved!=null) Directory.Move(saved,source);
                Items.Insert(Math.Min(index,Items.Count),item);
                try { SaveChanges(); }
                catch {
                    Items.Remove(item);
                    if (saved!=null) Directory.Move(source,saved);
                    throw;
                }
            };
        }

        public void RemoveEntry(TEntity entity)
        {
            if (Deployment.IsManaged(entity)) throw new IOException("Disable this managed item before removing it.");
            base.Delete(entity);
        }

        public override void Delete(TEntity entity)
        {
            if (entity.IsEnabled) throw new IOException("Disable this item before deleting it.");
            try
            {
                entity.Directory.DeleteRecursive();
            }
            catch (Exception) { }
            
            base.Delete(entity);
        }

        public void DisableAll(Game currentGame)
        {
            foreach (TEntity entity in GetByGame(currentGame).Where(x => x.IsEnabled))
            {
                entity.Disable();
                entity.IsEnabled = false;
                SaveChanges();
            }

            SaveChanges();
        }

        public List<TEntity> GetByGame(Game game)
        {
            return Items.Where(entity => entity.Game.Equals(game)).ToList();
        }

        public void DeleteByGame(Game game)
        {
            List<TEntity> entities = Items.Where(entity => entity.Game.Equals(game)).ToList();

            foreach (TEntity entity in entities)
                Delete(entity);
        }

        public void Rename(TEntity entity, string newName)
        {
            entity.Directory.Rename(newName);
            entity.Name = newName;

            SaveChanges();
        }
    }
}
