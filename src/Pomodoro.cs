using System;
using System.Collections.Generic;
using System.Linq;

namespace Shiguang {
public sealed class PomodoroRhythm {
    public int Focus=25,Short=5,Long=15,Rounds=4;
    internal bool Valid(){
        return Focus>=1&&Focus<=180&&Short>=1&&Short<=60&&Long>=Short&&Long<=120&&Rounds>=1&&Rounds<=12;
    }
    internal PomodoroRhythm Copy(){return (PomodoroRhythm)MemberwiseClone();}
    internal bool Same(PomodoroRhythm other){
        return Focus==other.Focus&&Short==other.Short&&Long==other.Long&&Rounds==other.Rounds;
    }
}
internal struct PomodoroPhase {
    internal bool Rest;
    internal string Label;
    internal long Round,Remaining,Duration,Worked;
}
// Wall and Offset are cumulative whole seconds since the run started.
// Only an explicit skip needs to be written. Automatic transitions are derived from the UTC clock.
public struct SkippedBreak {
    public long Wall,Offset;
}
public sealed class PomodoroRun {
    public PomodoroRhythm Rhythm=new PomodoroRhythm();
    public List<SkippedBreak> Skips=new List<SkippedBreak>();
    internal PomodoroRun Copy(){
        return new PomodoroRun{Rhythm=Rhythm.Copy(),Skips=new List<SkippedBreak>(Skips)};
    }
    internal static bool Same(PomodoroRun a,PomodoroRun b){
        return a==b||(a!=null&&b!=null&&a.Rhythm.Same(b.Rhythm)&&a.Skips.SequenceEqual(b.Skips));
    }
    internal bool Valid(){
        if(Rhythm==null||!Rhythm.Valid()||Skips==null)return false;
        long previous=0,offset=0;
        foreach(var item in Skips){
            if(item.Wall<=previous||item.Wall>DateTime.MaxValue.Ticks/TimeSpan.TicksPerSecond)return false;
            var phase=PhaseAt(item.Wall+offset);
            if(!phase.Rest||offset+phase.Remaining!=item.Offset)return false;
            previous=item.Wall;offset=item.Offset;
        }
        return true;
    }
    // Locate the last applicable skip in either real time or the original schedule.
    long OffsetAt(long seconds,bool schedule){
        int low=0,high=Skips.Count;
        while(low<high){
            int mid=low+(high-low)/2;
            var item=Skips[mid];
            if(item.Wall+(schedule?item.Offset:0)<=seconds)low=mid+1;
            else high=mid;
        }
        return low==0?0:Skips[low-1].Offset;
    }
    PomodoroPhase PhaseAt(long seconds){
        long focus=Rhythm.Focus*60,rest=Rhythm.Short*60,last=Rhythm.Long*60;
        int rounds=Rhythm.Rounds;
        long cycle=(focus+rest)*rounds+last-rest;
        long within=seconds%cycle;
        long index=Math.Min(rounds-1,within/(focus+rest));
        long completed=seconds/cycle*rounds+index;
        long pos=within-index*(focus+rest);
        bool isRest=pos>=focus,isLong=index==rounds-1;
        long duration=!isRest?focus:isLong?last:rest;
        return new PomodoroPhase{Rest=isRest,Label=!isRest?"专注":isLong?"长休息":"短休息",
            Round=completed+1,Duration=duration,Remaining=duration-(isRest?pos-focus:pos),
            Worked=completed*focus+Math.Min(pos,focus)};
    }
    internal PomodoroPhase Phase(long wall){
        return PhaseAt(wall+OffsetAt(wall,false));
    }
    internal long WallForFocus(long seconds){
        if(seconds<=0)return 0;
        // A task finishing exactly at a focus boundary owes no trailing break.
        long breaks=(seconds-1)/(Rhythm.Focus*60);
        long schedule=seconds+60*(breaks*Rhythm.Short+breaks/Rhythm.Rounds*(Rhythm.Long-Rhythm.Short));
        return schedule-OffsetAt(schedule,true);
    }
    internal bool Skip(long wall){
        if(Skips.Count>0&&Skips.Last().Wall>=wall)return false;
        var phase=Phase(wall);
        if(!phase.Rest)return false;
        Skips.Add(new SkippedBreak{Wall=wall,Offset=OffsetAt(wall,false)+phase.Remaining});
        return true;
    }
}
public partial class Entry {
    public PomodoroRun Pomodoro;
    internal PomodoroPhase PomodoroPhase(DateTime now){
        var phase=Pomodoro.Phase(WallSeconds(now));
        // Overtime keeps the current round running past the task budget.
        if(TimerMode==Book.AutoFinish&&!phase.Rest&&Estimate>0){
            long left=Estimate*60L+ExtraSeconds-Logged-phase.Worked;
            if(left>0&&left<phase.Remaining){
                phase.Duration-=phase.Remaining-left;
                phase.Remaining=left;
            }
        }
        return phase;
    }
    internal long WallSeconds(DateTime now){
        return Running==0?0:(EndUtc(now)-Running)/TimeSpan.TicksPerSecond;
    }
    internal long WorkedSeconds(long wall){
        return Pomodoro==null?wall:Pomodoro.Phase(wall).Worked;
    }
    internal bool SkipBreak(DateTime now){
        if(Running==0||Pomodoro==null||
            (TimerMode==Book.AutoFinish&&now.ToUniversalTime().Ticks>=DeadlineUtc())||
            !Pomodoro.Skip(WallSeconds(now)))return false;
        Record("跳过剩余休息，开始下一轮专注",now);
        return true;
    }
}
}
