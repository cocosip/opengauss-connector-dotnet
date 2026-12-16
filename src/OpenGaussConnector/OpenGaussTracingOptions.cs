namespace OpenGaussConnector
{
    /// <summary>
    /// Options for the OpenGauss activity source. Every option is disabled by default so that spans never carry
    /// raw SQL, credentials, user names or exception details unless the application explicitly opts in.
    /// </summary>
    public class OpenGaussTracingOptions
    {
        /// <summary>
        /// Adds the raw command text as the <c>db.statement</c> tag. Disabled by default because SQL can contain
        /// literal values and other sensitive data.
        /// </summary>
        public bool IncludeSqlStatement { get; set; }

        /// <summary>
        /// Adds the <c>db.user</c> and password-free <c>db.connection_string</c> tags. Disabled by default.
        /// The connection string never contains the password, even when <c>Persist Security Info=true</c>.
        /// </summary>
        public bool IncludeConnectionDetails { get; set; }

        /// <summary>
        /// Adds the exception message and stack trace to the exception event and the error status description.
        /// Disabled by default because database errors may echo parameter values or other sensitive content.
        /// </summary>
        public bool IncludeExceptionDetails { get; set; }
    }
}
