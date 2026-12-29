// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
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
    /// Represents a page for acknowledging an event.
    /// <para>Представляет страницу для квитирования события.</para>
    /// </summary>
    public class EventAckModel(
        IWebContext webContext,
        IUserContext userContext,
        IClientAccessor clientAccessor,
        PluginContext pluginContext) : PageModel
    {
        public dynamic Dict { get; } = Locale.GetDictionary("Scada.Web.Plugins.PlgMain.Areas.Main.Pages.EventAck");

        public FormMessages Messages { get; private set; } = new();
        public Event Event { get; private set; } = null;
        public EventFormatted EventF { get; private set; } = null;
        public bool AckAllowed { get; private set; } = false;
        public bool CloseModal { get; private set; } = false;
        
        [BindProperty]
        public string AckNote { get; set; }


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

        private Event GetEvent(int archiveBit, long eventId, out Right right)
        {
            try
            {
                Event ev = clientAccessor.ScadaClient.GetEventByID(archiveBit, eventId);

                if (ev == null)
                {
                    Messages.Error = string.Format(Dict.EventNotFound, eventId);
                }
                else
                {
                    right = userContext.Rights.GetRightByObj(ev.ObjNum);
                    return ev;
                }
            }
            catch (Exception ex)
            {
                Messages.Error = WebPhrases.ClientError;
                webContext.Log.WriteError(ex, Messages.Error);
            }

            right = Right.Empty;
            return null;
        }

        private string GetEventText(int archiveBit, long eventId)
        {
            if (eventId <= 0) return "";

            try
            {
                Event ev = clientAccessor.ScadaClient.GetEventByID(archiveBit, eventId);
                return ev == null ? "" : ev.Text;
            }
            catch (Exception ex)
            {
                webContext.Log.WriteError(ex, WebPhrases.ClientError);
                return "";
            }
        }

        private EventFormatted FormatEvent(Event ev)
        {
            return new CnlDataFormatter(webContext.ConfigDatabase, userContext.TimeZone)
                .FormatEvent(ev);
        }

        private void AckEvent(Event ev, int userId, string note)
        {
            // create event for acknowledgement note
            DateTime timestamp = DateTime.UtcNow;
            long noteEventId = 0;

            if (!string.IsNullOrWhiteSpace(note))
            {
                noteEventId = ScadaUtils.GenerateUniqueID(timestamp);
                clientAccessor.ScadaClient.WriteEvent(GetArchiveMask(ev.CnlNum), new Event
                {
                    EventID = noteEventId,
                    Timestamp = timestamp,
                    Hidden = true,
                    CnlNum = ev.CnlNum,
                    ObjNum = ev.ObjNum,
                    DeviceNum = ev.DeviceNum,
                    Severity = Severity.Info,
                    TextFormat = EventTextFormat.AckNote,
                    Text = note,
                });
            }

            // acknowledge event
            clientAccessor.ScadaClient.AckEvent(new EventAck
            {
                EventID = ev.EventID,
                Timestamp = timestamp,
                UserID = userId,
                NoteEventID = noteEventId
            });
        }

        public IActionResult OnGet(long eventId, int? archiveBit)
        {
            int archiveBitValue = GetArchiveBit(archiveBit);
            Event = GetEvent(archiveBitValue, eventId, out Right right);

            if (Event == null) return Page();
            if (!right.View) return Forbid();

            EventF = FormatEvent(Event);
            AckAllowed = !Event.Ack && Event.AckRequired && right.Control;
            AckNote = GetEventText(archiveBitValue, Event.AckNoteEventID);

            if (!right.Control)
            {
                Messages.Warning = Dict.NoRights;
            }

            if (AckAllowed)
            {
                Messages.Primary = Dict.AckTip;
            }

            return Page();
        }

        public IActionResult OnPost(long eventId, int? archiveBit)
        {
            int archiveBitValue = GetArchiveBit(archiveBit);
            Event = GetEvent(archiveBitValue, eventId, out Right right);

            if (Event == null) return Page();
            if (!right.Control) return Forbid();

            try
            {
                AckEvent(Event, User.GetUserID(), AckNote);
                Messages.Success = Dict.AckCompleted;
                CloseModal = true;
            }
            catch (Exception ex)
            {
                Messages.Error = WebPhrases.ClientError;
                webContext.Log.WriteError(ex, Messages.Error);
            }

            return Page();
        }
    }
}
