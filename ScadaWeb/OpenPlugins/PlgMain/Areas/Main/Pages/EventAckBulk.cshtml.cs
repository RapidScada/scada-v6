// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Caching.Memory;
using Scada.Lang;
using Scada.Web.Plugins.PlgMain.Code;

namespace Scada.Web.Plugins.PlgMain.Areas.Main.Pages
{
    /// <summary>
    /// Represents a page for acknowledging multiple events.
    /// <para>Представляет страницу для квитирования нескольких событий.</para>
    /// </summary>
    public class EventAckBulkModel(
        IMemoryCache memoryCache) : PageModel
    {
        public dynamic Dict { get; } = Locale.GetDictionary(typeof(EventAckBulkModel).FullName);

        public FormMessages Messages { get; private set; } = new();
        public bool AckAllowed { get; private set; } = false;
        public bool CloseModal { get; private set; } = false;

        [BindProperty]
        public string AckNote { get; set; }
        [BindProperty]
        public long[] EventIds { get; set; }
        [BindProperty]
        public int? ArchiveBit { get; set; }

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

        public void OnPost()
        {
        }
    }
}
