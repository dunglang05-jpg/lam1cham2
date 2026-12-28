namespace LamMotCham.Infrastructure.Windows;

public sealed record CleanupItem(string Id,string Title,string Root,string Pattern,bool Recursive,bool NeedsAdmin);
public sealed record CleanupScan(string Id,long Bytes,int Files);
public sealed record CleanupResult(long Bytes,int Deleted,int Skipped);

public sealed class CleanupService
{
    public static IReadOnlyList<CleanupItem> Catalog { get; } =
    [
        new("user-temp","File tạm người dùng",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp"),"*",true,false),
        new("windows-temp","File tạm Windows",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Temp"),"*",true,true),
        new("thumbcache","Thumbnail cache",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","Windows","Explorer"),"thumbcache_*.db",false,false)
    ];

    private static IEnumerable<string> Candidates(CleanupItem item)
    {
        if (item.NeedsAdmin&&!LocalPaths.IsAdministrator())yield break;
        if(!Directory.Exists(item.Root))yield break;
        if((File.GetAttributes(item.Root)&FileAttributes.ReparsePoint)!=0)yield break;
        var options=new EnumerationOptions { RecurseSubdirectories=item.Recursive, IgnoreInaccessible=true,
            AttributesToSkip=FileAttributes.ReparsePoint, MaxRecursionDepth=12 };
        foreach(string file in Directory.EnumerateFiles(item.Root,item.Pattern,options))
        {
            FileInfo info;
            try {info=new FileInfo(file);if(!Safe(item,info))continue;}catch{continue;}
            yield return file;
        }
    }
    private static bool Safe(CleanupItem item, FileInfo info)
    {
        string root=Path.GetFullPath(item.Root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!info.Exists || !info.FullName.StartsWith(root,StringComparison.OrdinalIgnoreCase) ||
           (info.Attributes&FileAttributes.ReparsePoint)!=0 || info.LastWriteTimeUtc>DateTime.UtcNow.AddHours(-24))return false;
        // Re-check every parent directory below the approved root before deletion.
        for(DirectoryInfo? dir=info.Directory;dir is not null&&dir.FullName.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase);dir=dir.Parent)
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    public Task<IReadOnlyList<CleanupScan>> ScanAsync()=>Task.Run<IReadOnlyList<CleanupScan>>(()=>
    {
        var list=new List<CleanupScan>();
        foreach(var item in Catalog)
        {
            long bytes=0;int count=0;
            try {foreach(var path in Candidates(item)){try{bytes+=new FileInfo(path).Length;count++;}catch{}}}catch{}
            list.Add(new(item.Id,bytes,count));
        }
        return list;
    });
    public Task<CleanupResult> CleanAsync(IEnumerable<string> ids)=>Task.Run(()=>
    {
        var selected=ids.ToHashSet();long bytes=0;int deleted=0, skipped=0;
        foreach(var item in Catalog.Where(x=>selected.Contains(x.Id)))
        {
            try
            {
                foreach(string path in Candidates(item))
                {
                    try
                    {
                        var info=new FileInfo(path);
                        if(!Safe(item,info)){skipped++;continue;}
                        long length=info.Length;info.Delete();bytes+=length;deleted++;
                    }
                    catch{skipped++;}
                }
            }
            catch{skipped++;}
        }
        return new CleanupResult(bytes,deleted,skipped);
    });
}
