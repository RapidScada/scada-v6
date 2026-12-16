// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Scada.Web.Plugins.PlgMain.Areas.Main.Pages
{
    /// <summary>
    /// Represents a page for acknowledging multiple events.
    /// <para>Представляет страницу для квитирования нескольких событий.</para>
    /// </summary>
    public class EventAckBulkModel : PageModel
    {
        public bool HasError { get; private set; } = false;
        public string Message { get; private set; } = "";
        public bool AckAllowed { get; private set; } = true;//false;
        public bool CloseModal { get; private set; } = false;

        [BindProperty(SupportsGet = true)]
        public int? ArchiveBit { get; set; } = null;
        [BindProperty(SupportsGet = true)]
        public long[] Ids { get; set; } = [];
        [BindProperty]
        public string AckNote { get; set; }

        public void OnGet()
        {
        }

        public void OnPost()
        {
        }
    }
}
