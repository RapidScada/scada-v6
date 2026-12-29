// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Scada.Data.Const;
using Scada.Data.Entities;
using Scada.Data.Models;
using Scada.Lang;
using Scada.Web.Plugins.PlgMain.Report;
using Scada.Web.Services;
using Scada.Web.Users;

namespace Scada.Web.Plugins.PlgMain.Areas.Main.Pages
{
    /// <summary>
    /// Represents a page for entering arguments for an event report.
    /// <para>Представляет страницу для ввода аргументов отчёта по событиям.</para>
    /// </summary>
    public class EventReportModel(
        IWebContext webContext,
        IUserContext userContext) : PageModel
    {
        public dynamic Dict { get; } = Locale.GetDictionary("Scada.Web.Plugins.PlgMain.Areas.Main.Pages.EventReport");
        public DateTime StartTime { get; private set; }
        public DateTime EndTime { get; private set; }


        public IEnumerable<SelectListItem> GetArchiveItems()
        {
            return webContext.ConfigDatabase.ArchiveTable
                .Where(a => a.ArchiveKindID == ArchiveKindID.Events)
                .OrderBy(a => a.Name)
                .Select(a => new SelectListItem
                {
                    Text = a.Name,
                    Value = a.Code,
                    Selected = a.Code == EventReportBuilder.DefaultArchiveCode
                });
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

        public void OnGet()
        {
            StartTime = userContext.ConvertTimeFromUtc(DateTime.UtcNow).Date;
            EndTime = StartTime.AddDays(1.0);
        }
    }
}
