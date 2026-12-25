using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Windows.Media.Imaging;

namespace BinItOrKeepIt
{
    public enum PhotoDecision
    {
        Undecided = 0,
        Keep = 1,
        Bin = 2
    }

    public sealed class FolderScanResult
    {
        public string FolderPath { get; set; }
        public string FolderName { get; set; }
        public bool IncludeSubfolders { get; set; }
        public List<string> PhotoPaths { get; set; }
        public int VideoCount { get; set; }

        public FolderScanResult()
        {
            PhotoPaths = new List<string>();
        }
    }

    public sealed class LoadedPhoto
    {
        public string FilePath { get; set; }
        public BitmapSource Image { get; set; }
        public string DateCaption { get; set; }
        public bool IsCorrupted { get; set; }
        public string ErrorMessage { get; set; }
        public string PreviewBadge { get; set; }
        public long FileSizeBytes { get; set; }
        public string DetectedType { get; set; }
    }

    public sealed class UndoEntry
    {
        public int Index { get; set; }
        public string FilePath { get; set; }
        public PhotoDecision PreviousDecision { get; set; }
        public string PreviousMoveFolder { get; set; }
    }

    [DataContract]
    public sealed class SavedDecisionEntry
    {
        [DataMember(Name = "p")]
        public string RelativePath { get; set; }

        [DataMember(Name = "d")]
        public int Decision { get; set; }

        [DataMember(Name = "m")]
        public string MoveFolder { get; set; }
    }

    [DataContract]
    public sealed class SavedSession
    {
        [DataMember(Name = "folder")]
        public string FolderPath { get; set; }

        [DataMember(Name = "subfolders")]
        public bool IncludeSubfolders { get; set; }

        [DataMember(Name = "index")]
        public int CurrentIndex { get; set; }

        [DataMember(Name = "updated")]
        public string LastUpdatedIso { get; set; }

        [DataMember(Name = "items")]
        public List<SavedDecisionEntry> Decisions { get; set; }

        public SavedSession()
        {
            Decisions = new List<SavedDecisionEntry>();
        }
    }

    [DataContract]
    public sealed class AppStateData
    {
        [DataMember(Name = "lastFolder")]
        public string LastFolderPath { get; set; }

        [DataMember(Name = "sessions")]
        public List<SavedSession> Sessions { get; set; }

        [DataMember(Name = "moveFolders")]
        public List<string> MoveFolders { get; set; }

        public AppStateData()
        {
            Sessions = new List<SavedSession>();
            MoveFolders = new List<string>();
        }
    }

    public sealed class MoveRequest
    {
        public string SourcePath { get; set; }
        public string DestinationFolder { get; set; }
    }

    public sealed class RecycleResult
    {
        public int MovedCount { get; set; }
        public List<string> FailedFiles { get; set; }

        public RecycleResult()
        {
            FailedFiles = new List<string>();
        }
    }

    public sealed class MoveBatchResult
    {
        public int MovedCount { get; set; }
        public int AlreadyInFolderCount { get; set; }
        public Dictionary<string, int> MissingFolders { get; set; }
        public List<string> FailedFiles { get; set; }

        public MoveBatchResult()
        {
            MissingFolders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            FailedFiles = new List<string>();
        }
    }

    public sealed class OrganiseResult
    {
        public int BinnedCount { get; set; }
        public List<string> BinFailedFiles { get; set; }
        public int MovedToFoldersCount { get; set; }
        public int AlreadyInFolderCount { get; set; }
        public Dictionary<string, int> MissingFolders { get; set; }
        public List<string> MoveFailedFiles { get; set; }

        public OrganiseResult()
        {
            BinFailedFiles = new List<string>();
            MissingFolders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            MoveFailedFiles = new List<string>();
        }
    }
}
