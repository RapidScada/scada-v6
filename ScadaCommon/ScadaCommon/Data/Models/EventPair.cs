/*
 * Copyright 2026 Rapid Software LLC
 * 
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 * 
 *     http://www.apache.org/licenses/LICENSE-2.0
 * 
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 * 
 * 
 * Product  : Rapid SCADA
 * Module   : ScadaCommon
 * Summary  : Represents a pair consisting of an event and its formatted (display-ready) counterpart
 * 
 * Author   : Mikhail Shiryaev
 * Created  : 2026
 * Modified : 2026
 */

namespace Scada.Data.Models
{
    /// <summary>
    /// Represents a pair consisting of an event and its formatted counterpart.
    /// </summary>
    public class EventPair
    {
        /// <summary>
        /// Gets or sets the original event.
        /// </summary>
        public Event Event { get; set; }

        /// <summary>
        /// Gets or sets the formatted representation of the event.
        /// </summary>
        public EventFormatted Formatted { get; set; }
    }
}
