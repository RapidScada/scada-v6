// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Caching.Memory;
using Scada.Data.Models;
using Scada.Data.Tables;
using Scada.Lang;
using Scada.Web.Components;
using Scada.Web.Lang;
using Scada.Web.Plugins.PlgMain.Code;
using Scada.Web.Services;

namespace Scada.Web.Plugins.PlgMain.Areas.Main.Pages
{
    /// <summary>
    /// Represents a page containing an event list.
    /// <para>Представляет страницу, содержащую список событий.</para>
    /// </summary>
    public class EventLogModel(
        IWebContext webContext,
        IUserContext userContext,
        IClientAccessor clientAccessor,
        PluginContext pluginContext,
        IMemoryCache memoryCache) : PageModel
    {
        private const string PageSizeCookieName = "EventLog.PageSize";
        private static readonly TimeSpan EventLogCacheExpiration = TimeSpan.FromSeconds(60);

        public dynamic Dict { get; } = Locale.GetDictionary(typeof(EventLogModel).FullName);

        [BindProperty]
        public DateTime StartTime { get; set; }
        [BindProperty]
        public DateTime EndTime { get; set; }
        [BindProperty]
        public int ObjNum { get; set; }
        [BindProperty]
        public int Status { get; set; }
        [BindProperty]
        public int MaxSeverity { get; set; }
        [BindProperty]
        public string Ack { get; set; }
        [BindProperty]
        public int PageIndex { get; set; }
        [BindProperty]
        public int PageSize { get; set; }


        private void InitFilters()
        {
            StartTime = userContext.ConvertTimeFromUtc(DateTime.UtcNow).Date;
            EndTime = StartTime.AddDays(1.0);
            ObjNum = 0;
            Status = -1;
            MaxSeverity = 0;
            Ack = "";
            PageIndex = 0;
            PageSize = this.GetPageCookie(PageSizeCookieName, PaginatedList.DefaultPageSize);
        }

        private List<EventPair> GetEventPairs(bool clearCache)
        {
            int archiveBit = GetArchiveBit();
            TimeRange timeRange = GetTimeRange();
            DataFilter eventFilter = GetEventFilter();
            string cacheKey = PluginCache.GetKey(PluginCachePrefix.EventLog,
                archiveBit, timeRange.Key, eventFilter.Key);

            if (clearCache)
            {
                memoryCache.Remove(cacheKey);
            }

            return memoryCache.GetOrCreate(
                cacheKey,
                entry =>
                {
                    entry.SetAbsoluteExpiration(EventLogCacheExpiration);
                    CnlDataFormatter formatter = new(webContext.ConfigDatabase, userContext.TimeZone);
                    return clientAccessor.ScadaClient
                        .GetEvents(archiveBit, timeRange, eventFilter, false, out _)
                        .Select(ev => new EventPair { Event = ev, Formatted = formatter.FormatEvent(ev)})
                        .ToList();
                });
        }

        private EventPair GetEventPair(long eventId)
        {
            int archiveBit = GetArchiveBit();
            Event ev = clientAccessor.ScadaClient.GetEventByID(archiveBit, eventId);
            
            if (ev == null)
            {
                return null;
            }

            CnlDataFormatter formatter = new(webContext.ConfigDatabase, userContext.TimeZone);
            return new EventPair { Event = ev, Formatted = formatter.FormatEvent(ev) };
        }

        private int GetArchiveBit()
        {
            return webContext.ConfigDatabase.FindArchiveBit(
                pluginContext.Options.EventArchiveCode, Data.Const.ArchiveBit.Event);
        }

        private TimeRange GetTimeRange()
        {
            return new TimeRange(
                userContext.ConvertTimeToUtc(StartTime),
                userContext.ConvertTimeToUtc(EndTime),
                true);
        }

        private DataFilter GetEventFilter()
        {
            DataFilter dataFilter = new(typeof(Event));
            dataFilter.AddCondition("Hidden", FilterOperator.Equals, false);

            if (ObjNum > 0)
            {
                dataFilter.AddCondition("ObjNum", FilterOperator.In, 
                    webContext.ConfigDatabase.GetObjNumHierarchy(ObjNum, userContext.Rights));
            }

            if (Status >= 0)
            {
                dataFilter.AddCondition("CnlStat", FilterOperator.Equals, Status);
            }

            if (MaxSeverity > 0)
            {
                dataFilter.AddCondition("Severity", FilterOperator.Between, [1, MaxSeverity]);
            }

            if (!string.IsNullOrEmpty(Ack))
            {
                dataFilter.AddCondition("Ack", FilterOperator.Equals, Ack == "true");
            }

            return dataFilter;
        }

        private bool ValidateTimeRange(out string errMsg)
        {
            if (StartTime > EndTime)
            {
                errMsg = Dict.InvalidPeriod;
                return false;
            }

            int maxReportPeriod = pluginContext.Options.MaxReportPeriod;

            if (maxReportPeriod > 0 && (EndTime - StartTime).TotalDays > maxReportPeriod)
            {
                errMsg = string.Format(Dict.PeriodTooLong, maxReportPeriod);
                return false;
            }

            errMsg = "";
            return true;
        }

        private IActionResult CreateEventLogTable(bool clearCache)
        {
            if (ValidateTimeRange(out string errMsg))
            {
                this.SetPageCookieIfChanged(PageSizeCookieName, PageSize);
                return Partial("_EventLogTable", GetPaginatedEvents(clearCache));
            }
            else
            {
                return BadRequest(errMsg);
            }
        }

        private void ClearCache()
        {
            memoryCache.Remove(PluginCache.GetKey(
                PluginCachePrefix.EventLog,
                GetArchiveBit(), 
                GetTimeRange().Key, 
                GetEventFilter().Key));
        }


        public IEnumerable<SelectListItem> GetObjectItems()
        {
            return userContext.Objects.Select(o => new SelectListItem
            {
                Text = o.Text,
                Value = o.ObjNum.ToString(),
                Disabled = !o.Right.View
            });
        }

        public IEnumerable<SelectListItem> GetStatusItems()
        {
            return webContext.ConfigDatabase.CnlStatusTable.Enumerate().Select(cs => new SelectListItem
            {
                Text = cs.Name,
                Value = cs.CnlStatusID.ToString()
            });
        }

        public IEnumerable<SelectListItem> GetSeverityItems()
        {
            return
                [
                    new SelectListItem
                    {
                        Text = SeverityRange.Critical.Name,
                        Value = SeverityRange.Critical.Max.ToString()
                    },
                    new SelectListItem
                    {
                        Text = string.Format(Dict.SeverityFormat, SeverityRange.Major.Name),
                        Value = SeverityRange.Major.Max.ToString()
                    },
                    new SelectListItem
                    {
                        Text = string.Format(Dict.SeverityFormat, SeverityRange.Minor.Name),
                        Value = SeverityRange.Minor.Max.ToString()
                    }
                ];
        }

        public PaginatedList<EventPair> GetPaginatedEvents(bool clearCache)
        {
            return PaginatedList.Create(GetEventPairs(clearCache), PageIndex, PageSize);
        }

        public void OnGet()
        {
            InitFilters();
        }

        public IActionResult OnPost()
        {
            return CreateEventLogTable(false);
        }

        public IActionResult OnPostRefreshTable()
        {
            return CreateEventLogTable(true);
        }

        public IActionResult OnPostRefreshRow(long eventId)
        {
            EventPair eventPair = GetEventPair(eventId);

            if (eventPair == null)
            {
                return NotFound(WebPhrases.NoData);
            }

            ClearCache();
            return new PartialViewResult
            {
                ViewName = "_EventLogRow",
                ViewData = new ViewDataDictionary<EventPair>(ViewData, eventPair)
                {
                    ["Dict"] = Locale.GetDictionary(typeof(EventLogModel).FullName + ".EventLogTable")
                }
            };
        }
    }
}
