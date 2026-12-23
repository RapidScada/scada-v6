// Copyright (c) Rapid Software LLC. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

namespace Scada.Server.Modules.ModArcIotDb.Logic
{
    /// <summary>
    /// Converts timestamps between DateTime and IoTDB timestamp units.
    /// </summary>
    internal static class IotDbTime
    {
        private const long TicksPerMillisecond = TimeSpan.TicksPerMillisecond;
        private const long TicksPerMicrosecond = TimeSpan.TicksPerMillisecond / 1000;
        private const long NanosecondsPerTick = 100;

        /// <summary>
        /// Gets the number of UTC ticks elapsed since the Unix epoch.
        /// </summary>
        public static long GetUtcTicks(DateTime timestamp)
        {
            DateTime utc = timestamp.Kind switch
            {
                DateTimeKind.Utc => timestamp,
                DateTimeKind.Local => timestamp.ToUniversalTime(),
                _ => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
            };

            return utc.Ticks - DateTime.UnixEpoch.Ticks;
        }

        /// <summary>
        /// Converts a DateTime value to an IoTDB timestamp, rounding down.
        /// </summary>
        public static long ToIotDbTime(DateTime timestamp, IotDbTimestampPrecision precision)
        {
            return FloorToUnit(timestamp, precision);
        }

        /// <summary>
        /// Gets the IoTDB timestamp that is less than or equal to the specified DateTime.
        /// </summary>
        public static long FloorToUnit(DateTime timestamp, IotDbTimestampPrecision precision)
        {
            long ticks = GetUtcTicks(timestamp);

            return precision switch
            {
                IotDbTimestampPrecision.Millisecond => FloorDiv(ticks, TicksPerMillisecond),
                IotDbTimestampPrecision.Microsecond => FloorDiv(ticks, TicksPerMicrosecond),
                _ => checked(ticks * NanosecondsPerTick)
            };
        }

        /// <summary>
        /// Gets the IoTDB timestamp that is greater than or equal to the specified DateTime.
        /// </summary>
        public static long CeilToUnit(DateTime timestamp, IotDbTimestampPrecision precision)
        {
            long ticks = GetUtcTicks(timestamp);

            return precision switch
            {
                IotDbTimestampPrecision.Millisecond => CeilDiv(ticks, TicksPerMillisecond),
                IotDbTimestampPrecision.Microsecond => CeilDiv(ticks, TicksPerMicrosecond),
                _ => checked(ticks * NanosecondsPerTick)
            };
        }

        /// <summary>
        /// Converts an IoTDB timestamp to a DateTime value in UTC.
        /// </summary>
        public static DateTime FromIotDbTime(long timestamp, IotDbTimestampPrecision precision)
        {
            long ticks = precision switch
            {
                IotDbTimestampPrecision.Millisecond => checked(timestamp * TicksPerMillisecond),
                IotDbTimestampPrecision.Microsecond => checked(timestamp * TicksPerMicrosecond),
                _ => timestamp / NanosecondsPerTick
            };

            return DateTime.UnixEpoch.AddTicks(ticks);
        }

        private static long FloorDiv(long value, long divisor)
        {
            long quotient = value / divisor;
            return value < 0 && value % divisor != 0 ? quotient - 1 : quotient;
        }

        private static long CeilDiv(long value, long divisor)
        {
            long quotient = value / divisor;
            return value > 0 && value % divisor != 0 ? quotient + 1 : quotient;
        }
    }
}
