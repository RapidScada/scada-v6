// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Caching.Memory;
using Scada.Client;
using Scada.Data.Const;
using Scada.Data.Entities;
using Scada.Data.Models;
using Scada.Lang;
using Scada.Web.Lang;
using Scada.Web.Plugins.PlgMain.Code;
using Scada.Web.Services;

namespace Scada.Web.Plugins.PlgMain.Areas.Main.Pages
{
    /// <summary>
    /// Represents a page for acknowledging multiple events.
    /// <para>Представляет страницу для квитирования нескольких событий.</para>
    /// </summary>
    public class EventAckBulkModel(
        IWebContext webContext,
        IUserContext userContext,
        IClientAccessor clientAccessor,
        PluginContext pluginContext,
        IMemoryCache memoryCache) : PageModel
    {
        private class EventsMetadata
        {
            public int ArchiveMask { get; set; } = 0;
            public int CnlNum { get; set; } = 0;
            public int ObjNum { get; set; } = 0;
            public int DeviceNum { get; set; } = 0;
            public bool HasRightsToAll { get; set; } = true;
        }

        public dynamic Dict { get; } = Locale.GetDictionary(typeof(EventAckBulkModel).FullName);

        public FormMessages Messages { get; private set; } = new();
        public bool AckAllowed { get; private set; } = false;
        public bool CloseModal { get; private set; } = false;

        [BindProperty]
        public string AckNote { get; set; }
        [BindProperty]
        public long[] EventIds { get; set; }
        
        
        private int GetArchiveBit(int? archiveBitOrNull)
        {
            return archiveBitOrNull.HasValue && archiveBitOrNull > 0
                ? archiveBitOrNull.Value
                : webContext.ConfigDatabase.FindArchiveBit(pluginContext.Options.EventArchiveCode, ArchiveBit.Event);
        }

        private int GetArchiveMask(int cnlNum)
        {
            Cnl cnl = cnlNum > 0 ? webContext.ConfigDatabase.CnlTable.GetItem(cnlNum) : null;
            return cnl?.ArchiveMask ?? ArchiveMask.Default;
        }

        private List<Event> GetEvents(int archiveBit)
        {
            ScadaClient scadaClient = clientAccessor.ScadaClient;
            return EventIds.Select(id => scadaClient.GetEventByID(archiveBit, id)).ToList();
        }

        private EventsMetadata CollectMetadata(List<Event> events)
        {
            EventsMetadata meta = new();

            if (events.Count == 1)
            {
                Event ev = events[0];
                meta.ArchiveMask = GetArchiveMask(ev.CnlNum);
                meta.CnlNum = ev.CnlNum;
                meta.ObjNum = ev.ObjNum;
                meta.DeviceNum = ev.DeviceNum;
            }
            else if (events.Count > 0)
            {
                int mask = 0;

                foreach (Event ev in events)
                {
                    mask |= GetArchiveMask(ev.CnlNum);
                }

                meta.ArchiveMask = mask;
            }

            return meta;
        }

        private int AckEvents(List<Event> events, EventsMetadata meta, int userId, string note)
        {
            if (events.Count == 0) return 0;
            ScadaClient scadaClient = clientAccessor.ScadaClient;

            // create event for acknowledgement note
            DateTime timestamp = DateTime.UtcNow;
            long noteEventId = 0;

            if (!string.IsNullOrWhiteSpace(note))
            {
                noteEventId = ScadaUtils.GenerateUniqueID(timestamp);
                scadaClient.WriteEvent(meta.ArchiveMask, new Event
                {
                    EventID = noteEventId,
                    Timestamp = timestamp,
                    Hidden = true,
                    CnlNum = meta.CnlNum,
                    ObjNum = meta.ObjNum,
                    DeviceNum = meta.DeviceNum,
                    Severity = Severity.Info,
                    TextFormat = EventTextFormat.AckNote,
                    Text = note,
                });
            }

            // acknowledge events
            int affected = 0;

            foreach (Event ev in events)
            {
                bool ackEnabled = !ev.Ack && ev.AckRequired;
                bool hasRight = userContext.Rights.GetRightByObj(ev.ObjNum).Control;

                if (ackEnabled)
                {
                    if (hasRight)
                    {
                        scadaClient.AckEvent(new EventAck
                        {
                            EventID = ev.EventID,
                            Timestamp = timestamp,
                            UserID = userId,
                            NoteEventID = noteEventId
                        });
                        affected++;
                    }
                    else
                    {
                        meta.HasRightsToAll = false;
                    }
                }
            }

            return affected;
        }

        public void OnGet(long eventListId)
        {
            if (memoryCache.TryGetValue(PluginCache.GetKey(PluginCachePrefix.EventIdList, eventListId),
                out long[] eventIds) && eventIds != null)
            {
                EventIds = eventIds;

                if (EventIds.Length > 0)
                {
                    Messages.Primary = string.Format(Dict.AckTip, EventIds.Length);
                    AckAllowed = true;
                }
                else
                {
                    Messages.Warning = Dict.NoEvents;
                }
            }
            else
            {
                EventIds = [];
                Messages.Error = Dict.EventListNotFound;
            }
        }

        public void OnPost(int? archiveBit)
        {
            int archiveBitValue = GetArchiveBit(archiveBit);

            try
            {
                List<Event> events = GetEvents(archiveBitValue);
                EventsMetadata meta = CollectMetadata(events);
                int affected = AckEvents(events, meta, User.GetUserID(), AckNote);
                Messages.Success = string.Format(Dict.AckCompleted, affected);
                CloseModal = true;

                if (!meta.HasRightsToAll)
                {
                    Messages.Warning = Dict.NoRights;
                }
            }
            catch (Exception ex)
            {
                Messages.Error = WebPhrases.ClientError;
                webContext.Log.WriteError(ex, Messages.Error);
            }
        }
    }
}
