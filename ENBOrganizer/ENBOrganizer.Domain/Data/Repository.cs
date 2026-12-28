using ENBOrganizer.Domain.Entities;
using ENBOrganizer.Domain.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace ENBOrganizer.Domain.Data
{
    public class Repository<TEntity> where TEntity : EntityBase
    {
        // File dialogs can change the process directory. Never redirect library writes there.
        private readonly string _fileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, typeof(TEntity).Name + ".xml");

        private readonly Lazy<List<TEntity>> _items;

        public List<TEntity> Items { get { return _items.Value; } }

        public Repository()
        {
            _items = new Lazy<List<TEntity>>(Load);
        }

        private List<TEntity> Load()
        {
            // If the XML file does not exist, a new list is created and persisted to the file instead, e.g. on first launch.
            if (!File.Exists(_fileName))
                return new List<TEntity>();
            
            using (StreamReader reader = File.OpenText(_fileName))
            {
                XmlSerializer serializer = new XmlSerializer(typeof(List<TEntity>));
                return (List<TEntity>)serializer.Deserialize(reader);
            }
        }

        /// <exception cref="DuplicateEntityException" />
        public void Add(TEntity entity)
        {
            if (_items.Value.Contains(entity))
                throw new DuplicateEntityException(string.Empty);

            _items.Value.Add(entity);

            SaveChanges();
        }

        public void Delete(TEntity entity)
        {
            int index=Items.FindIndex(x=>ReferenceEquals(x,entity));
            if (index<0) index=Items.IndexOf(entity);
            if (index<0) return;
            var saved=Items[index];
            Items.RemoveAt(index);
            try { SaveChanges(); }
            catch { Items.Insert(index,saved); throw; }
        }

        public void SaveChanges()
        {
            var temp = _fileName + "." + Guid.NewGuid().ToString("N");
            using (StreamWriter reader = File.CreateText(temp))
            {
                XmlSerializer serializer = new XmlSerializer(typeof(List<TEntity>));
                serializer.Serialize(reader, _items.Value);
            }
            if (File.Exists(_fileName)) File.Replace(temp, _fileName, null);
            else File.Move(temp, _fileName);  
        }
    }
}
