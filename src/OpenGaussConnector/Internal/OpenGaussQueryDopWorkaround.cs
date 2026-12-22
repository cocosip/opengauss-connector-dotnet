using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector.Logging;
using OpenGaussConnector.Util;

namespace OpenGaussConnector.Internal
{
    /// <summary>
    /// Works around openGauss single-node SMP (Stream) plans ignoring the binary result format requested in Bind.
    /// </summary>
    /// <remarks>
    /// On openGauss releases before the upstream printtup fix (openGauss-server issue #8553, master commit
    /// 7a6ccb474b), a Streaming top consumer answers with text DataRow values while RowDescription still reports
    /// binary format. The binary type handlers then decode e.g. the one-byte text "1" as a four-byte integer.
    /// Keeping <c>query_dop</c> at 1 for the driver's session prevents the planner from choosing that Streaming
    /// operator, so binary results stay correct. Explicit <c>query_dop</c> startup options are left untouched.
    /// </remarks>
    static class OpenGaussQueryDopWorkaround
    {
        const string QueryDopSetting = "query_dop";

        internal const string SetStatement = "SET query_dop = 1";

        internal static async ValueTask<bool> Apply(
            PhysicalConnector connector, OpenGaussTimeout timeout, bool async, CancellationToken cancellationToken)
        {
            if (connector.DatabaseInfo.ProductVersion is null)
                return false;

            if (OptionsSpecifyQueryDop(connector.Settings.Options))
            {
                Log.Trace("query_dop was supplied in Options; leaving the server SMP setting untouched.", connector.Id);
                return false;
            }

            string? current;
            try
            {
                using var command = connector.CreateCommand("SHOW query_dop");
                if (timeout.IsSet)
                    command.CommandTimeout = (int)timeout.CheckAndGetTimeLeft().TotalSeconds;
                current = (async
                    ? await command.ExecuteScalarAsync(cancellationToken)
                    : command.ExecuteScalar()) as string;
            }
            catch (PostgresException e)
            {
                Log.Trace($"SHOW query_dop failed ({e.SqlState}); the SMP workaround is not applied.", connector.Id);
                return false;
            }

            if (!ShouldDisableSmp(current, connector.Settings.Options))
                return false;

            using (var command = connector.CreateCommand(SetStatement))
            {
                if (timeout.IsSet)
                    command.CommandTimeout = (int)timeout.CheckAndGetTimeLeft().TotalSeconds;
                if (async)
                    await command.ExecuteNonQueryAsync(cancellationToken);
                else
                    command.ExecuteNonQuery();
            }

            Log.Trace($"query_dop was {current}; set to 1 for this session to keep binary results correct on openGauss SMP.", connector.Id);
            return true;
        }

        /// <summary>
        /// Whether a session with the reported <c>query_dop</c> value needs the binary-result workaround.
        /// </summary>
        internal static bool ShouldDisableSmp(string? queryDopValue, string? startupOptions)
        {
            if (!int.TryParse(queryDopValue?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var dop) || dop <= 1)
                return false;

            return !OptionsSpecifyQueryDop(startupOptions);
        }

        internal static bool OptionsSpecifyQueryDop(string? startupOptions)
            => startupOptions is not null
               && startupOptions.IndexOf(QueryDopSetting, StringComparison.OrdinalIgnoreCase) >= 0;

        static readonly OpenGaussLogger Log = OpenGaussLogManager.CreateLogger(nameof(OpenGaussQueryDopWorkaround));
    }
}
