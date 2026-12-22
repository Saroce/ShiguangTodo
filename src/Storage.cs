using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace Shiguang {
static class Storage {
    const string Pointer="data-folder.txt";
    const string FileName="shiguang.db";
    public static string Resolve(string home){
        var path=Path.Combine(home,Pointer);
        string folder;
        try{folder=File.ReadAllText(path,Encoding.UTF8).Trim();}
        catch(FileNotFoundException){return home;}
        catch(DirectoryNotFoundException){return home;}
        if(!Path.IsPathRooted(folder)||!File.Exists(Path.Combine(folder,FileName)))
            throw new IOException("找不到上次使用的数据库，请检查磁盘和以下目录后重新打开。\n"+folder+"\n目录配置保存在 "+path);
        return folder;
    }
    static void Remember(string home,string folder){
        string path=Path.Combine(home,Pointer),tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var bytes=Encoding.UTF8.GetBytes(folder);fs.Write(bytes,0,bytes.Length);fs.Flush(true);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static Database Migrate(string home,string source,string target,Database current,Book book){
        target=Path.GetFullPath(target);
        if(String.Equals(Path.GetFullPath(source).TrimEnd('\\'),target.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
            throw new IOException("所选目录就是当前数据目录。");
        Directory.CreateDirectory(target);
        if(Directory.EnumerateFileSystemEntries(target,"shiguang.db*").Any())
            throw new IOException("目标中已有拾光数据库或备份。为避免覆盖，请选择其他目录或新建文件夹。");
        current.Save(book);
        var files=Directory.GetFiles(source,"shiguang.db.????????.bak")
            .Where(f=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f),@"^shiguang\.db\.\d{8}\.bak$"))
            .Concat(new[]{Path.Combine(source,FileName)});
        var created=new List<string>();
        Database next=null;
        try{
            foreach(var file in files){
                var dest=Path.Combine(target,Path.GetFileName(file));
                using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created.Add(dest);
                    input.CopyTo(output);output.Flush(true);
                    if(output.Length!=input.Length)throw new IOException("复制文件不完整。");
                }
            }
            next=new Database(target);
            current.VerifyCopy(next);
            Remember(home,target);
            return next;
        }catch{
            if(next!=null)next.Dispose();
            foreach(string path in created){
                try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            throw;
        }
    }
}
partial class App {
    class FolderOwner:Forms.IWin32Window {
        public IntPtr Handle{get;set;}
    }
    void ChangeFolder(){
        using(var chooser=new Forms.FolderBrowserDialog{Description="选择新的拾光数据目录，可新建文件夹。原目录将保留备份。",ShowNewFolderButton=true,SelectedPath=root}){
            if(chooser.ShowDialog(new FolderOwner{Handle=new WindowInteropHelper(main).Handle})!=Forms.DialogResult.OK)return;
            string dest=chooser.SelectedPath;
            if(!Notice("更改数据目录","将任务、分类、设置、计时记录和自动备份复制到下方目录。校验后切换到新目录，并保留原文件。",dest,"开始迁移"))return;
            try{
                var old=db;
                db=Storage.Migrate(home,root,dest,old,data);
                root=dest;old.Dispose();
            }catch(Exception ex){
                Notice("迁移未完成","仍在使用原目录，现有数据已保留。",ex.Message);return;
            }
            Refresh();Notice("迁移完成","数据已校验，今后的保存和自动备份将写入新目录。",root,success:true);
        }
    }
}
}
