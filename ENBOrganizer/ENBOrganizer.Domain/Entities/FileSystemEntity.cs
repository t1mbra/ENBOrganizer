using ENBOrganizer.Util;
using ENBOrganizer.Util.IO;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace ENBOrganizer.Domain.Entities
{
#pragma warning disable CS0659 // Type overrides Object.Equals(object o) but does not override Object.GetHashCode()
    public abstract class FileSystemEntity : EntityBase
#pragma warning restore CS0659 // Type overrides Object.Equals(object o) but does not override Object.GetHashCode()
    {
        public Game Game { get; set; }

        [XmlIgnore]
        public bool FolderMissing { get { return !System.IO.Directory.Exists(Directory.FullName); } }
        public void RefreshFolder() { RaisePropertyChanged(nameof(FolderMissing)); }

        private bool _isEnabled;

        public bool IsEnabled
        {
            get { return _isEnabled; }
            set
            {
                _isEnabled = value;
                RaisePropertyChanged(nameof(IsEnabled));
            }
        }

        [XmlIgnore]
        public abstract DirectoryInfo Directory { get; }

        public FileSystemEntity() { } // Required for XML serialization.

        public FileSystemEntity(string name, Game game)
            : base(name)
        {
            Game = game;
        }

        public void Enable() { Deployment.Set(this,true); }
        public void Disable() { Deployment.Set(this,false); }
        public void Sync() { Deployment.Sync(this); }

        public void ChangeState()
        {
            if (IsEnabled)
                Disable();
            else
                Enable();

            IsEnabled = !IsEnabled;
        }

        public override bool Equals(object other)
        {
            FileSystemEntity entity = other as FileSystemEntity;

            if (entity == null)
                return false;

            return Name.EqualsIgnoreCase(entity.Name) && Game.Equals(entity.Game);
        }
    }
}
