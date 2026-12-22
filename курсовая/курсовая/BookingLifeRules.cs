using System;
using System.Collections.Generic;
using System.Linq;

namespace курсовая
{
    internal static class BookingLifeRules
    {
        internal const int Expected=1,CheckedIn=2,CheckedOut=3,Canceled=4;
        internal static bool CanEdit(bool legacy,int state,DateTime start,DateTime today)
        {return !legacy && state==Expected && start.Date>today.Date;}
        internal static bool CanCheckIn(bool legacy,int state,DateTime start,DateTime end,DateTime today)
        {return !legacy && state==Expected && start.Date<=today.Date && end.Date>today.Date;}
        internal static bool CanCheckOut(bool legacy,int state)
        {return !legacy && state==CheckedIn;}
        internal static bool CanCancel(bool legacy,int state,DateTime start,DateTime today)
        {return state==Expected && (!legacy || start.Date>today.Date);}
        internal static bool Reprice(int oldRoom,int newRoom,DateTime oldStart,DateTime newStart,
            DateTime oldEnd,DateTime newEnd,IEnumerable<int> oldOptions,IEnumerable<int> newOptions)
        {
            return oldRoom!=newRoom || oldStart.Date!=newStart.Date || oldEnd.Date!=newEnd.Date
                || !new HashSet<int>(oldOptions).SetEquals(newOptions);
        }
        // Чистая модель того же правила, которое реализовано SQL-предикатом BookedIds.
        internal static bool Blocks(bool legacy,int state,DateTime plannedStart,DateTime plannedEnd,
            DateTime? actualStart,DateTime? actualEnd,DateTime queryStart,DateTime queryEnd,DateTime today)
        {
            if(state==Canceled)return false;
            if(legacy)
                return state==Expected && plannedStart.Date<queryEnd.Date && plannedEnd.Date>queryStart.Date;
            if(state==Expected)
                return plannedStart.Date<queryEnd.Date && plannedEnd.Date>queryStart.Date;
            if(state==CheckedIn)
                return (plannedStart.Date<queryEnd.Date && plannedEnd.Date>queryStart.Date)
                    || (plannedEnd.Date<=today.Date && queryEnd.Date>today.Date);
            if(state==CheckedOut && actualStart.HasValue && actualEnd.HasValue)
                return actualEnd.Value.Date>actualStart.Value.Date
                    && actualStart.Value.Date<queryEnd.Date && actualEnd.Value.Date>queryStart.Date;
            return false;
        }
        internal static bool SamePrices(IDictionary<int,double> a,IDictionary<int,double> b)
        {return a.Count==b.Count && a.All(x=>b.ContainsKey(x.Key) && b[x.Key]==x.Value);}
    }
}
