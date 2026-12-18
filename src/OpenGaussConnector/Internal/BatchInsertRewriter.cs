using System;
using System.Collections.Generic;
using System.Text;

namespace OpenGaussConnector.Internal
{
    /// <summary>
    /// Collapses a run of single-row <c>INSERT INTO ... VALUES (...)</c> batch commands into one
    /// multi-row INSERT when the <c>ReWriteBatchedInserts</c> connection string setting is enabled.
    /// Only the simple VALUES shape is rewritten; any other statement shape leaves the batch unchanged.
    /// </summary>
    static class BatchInsertRewriter
    {
        internal static bool Rewrite(List<OpenGaussBatchCommand> commands)
        {
            if (commands.Count < 2)
                return false;

            if (!TryParse(commands[0].FinalCommandText, out var first))
                return false;

            var bodies = new List<string>(commands.Count);
            var parameters = new List<OpenGaussParameter>();
            var totalParameters = 0;

            foreach (var command in commands)
            {
                if (command.PreparedStatement is not null || !TryParse(command.FinalCommandText, out var shape))
                    return false;
                if (shape.Head != first.Head || shape.Tail != first.Tail || shape.Template != first.Template)
                    return false;
                if (shape.ParameterCount != command.PositionalParameters.Count)
                    return false;

                bodies.Add(shape.Body);
                parameters.AddRange(command.PositionalParameters);
                totalParameters += shape.ParameterCount;
                if (totalParameters > ushort.MaxValue)
                    return false;
            }

            var sql = new StringBuilder(first.Head);
            var offset = 0;
            for (var i = 0; i < bodies.Count; i++)
            {
                if (i > 0)
                    sql.Append("),(");
                sql.Append(Renumber(bodies[i], offset));
                offset += commands[i].PositionalParameters.Count;
            }
            sql.Append(first.Tail);

            commands[0].FinalCommandText = sql.ToString();
            commands[0].PositionalParameters = parameters;
            if (commands.Count > 1)
                commands.RemoveRange(1, commands.Count - 1);
            return true;
        }

        static bool TryParse(string? sql, out InsertShape shape)
        {
            shape = default;
            if (sql is null)
                return false;

            if (!TryFindKeyword(sql, "INSERT", 0, out var insertAt) || insertAt != 0)
                return false;

            if (!TryFindKeyword(sql, "VALUES", 0, out var valuesAt))
                return false;

            var open = valuesAt + "VALUES".Length;
            while (open < sql.Length && char.IsWhiteSpace(sql[open]))
                open++;
            if (open >= sql.Length || sql[open] != '(')
                return false;

            var close = FindMatchingParen(sql, open);
            if (close < 0)
                return false;
            // A trailing RETURNING clause is part of the tail; other trailing text is allowed too.
            if (TryFindKeyword(sql, "VALUES", valuesAt + 1, out _))
                return false;

            var body = sql.Substring(open + 1, close - open - 1);
            if (!TryScanParameters(body, out var template, out var count) || count == 0)
                return false;

            shape = new InsertShape(sql.Substring(0, open + 1), body, sql.Substring(close), template, count);
            return true;
        }

        readonly struct InsertShape
        {
            internal readonly string Head;
            internal readonly string Body;
            internal readonly string Tail;
            internal readonly string Template;
            internal readonly int ParameterCount;

            internal InsertShape(string head, string body, string tail, string template, int parameterCount)
            {
                Head = head;
                Body = body;
                Tail = tail;
                Template = template;
                ParameterCount = parameterCount;
            }
        }

        static bool TryFindKeyword(string sql, string keyword, int start, out int index)
        {
            for (var i = start; i < sql.Length - keyword.Length; i++)
            {
                if (!string.Compare(sql, i, keyword, 0, keyword.Length, StringComparison.OrdinalIgnoreCase).Equals(0))
                    continue;
                if (i > 0 && (char.IsLetterOrDigit(sql[i - 1]) || sql[i - 1] == '_'))
                    continue;
                if (i + keyword.Length < sql.Length &&
                    (char.IsLetterOrDigit(sql[i + keyword.Length]) || sql[i + keyword.Length] == '_'))
                    continue;
                index = i;
                return true;
            }

            index = -1;
            return false;
        }

        static int FindMatchingParen(string sql, int open)
        {
            var depth = 0;
            for (var i = open; i < sql.Length; i++)
            {
                var c = sql[i];
                if (c == '\'' || c == '"')
                {
                    i = SkipQuoted(sql, i) - 1;
                    continue;
                }
                if (c == '(')
                    depth++;
                else if (c == ')' && --depth == 0)
                    return i;
            }

            return -1;
        }

        static int SkipQuoted(string sql, int i)
        {
            var quote = sql[i];
            i++;
            while (i < sql.Length)
            {
                if (sql[i] == quote)
                {
                    if (i + 1 < sql.Length && sql[i + 1] == quote)
                    {
                        i += 2;
                        continue;
                    }
                    return i + 1;
                }
                i++;
            }
            return i;
        }

        static bool TryScanParameters(string body, out string template, out int count)
        {
            var sb = new StringBuilder(body.Length);
            count = 0;
            var max = 0;
            for (var i = 0; i < body.Length; i++)
            {
                var c = body[i];
                if (c == '\'' || c == '"')
                {
                    var quoteEnd = SkipQuoted(body, i);
                    sb.Append(body, i, quoteEnd - i);
                    i = quoteEnd - 1;
                    continue;
                }
                if (c != '$' || i + 1 >= body.Length || !char.IsDigit(body[i + 1]))
                {
                    sb.Append(c);
                    continue;
                }

                var start = i + 1;
                var end = start;
                while (end < body.Length && char.IsDigit(body[end]))
                    end++;
                var n = int.Parse(body.Substring(start, end - start));
                count++;
                if (n > max)
                    max = n;
                sb.Append('$').Append('#');
                i = end - 1;
            }

            template = sb.ToString();
            if (count == 0 || max != count)
                return false;
            return true;
        }

        static string Renumber(string body, int offset)
        {
            if (offset == 0)
                return body;

            var sb = new StringBuilder(body.Length + 8);
            for (var i = 0; i < body.Length; i++)
            {
                var c = body[i];
                if (c == '\'' || c == '"')
                {
                    var quoteEnd = SkipQuoted(body, i);
                    sb.Append(body, i, quoteEnd - i);
                    i = quoteEnd - 1;
                    continue;
                }
                if (c != '$' || i + 1 >= body.Length || !char.IsDigit(body[i + 1]))
                {
                    sb.Append(c);
                    continue;
                }

                var end = i + 1;
                while (end < body.Length && char.IsDigit(body[end]))
                    end++;
                sb.Append('$').Append(int.Parse(body.Substring(i + 1, end - i - 1)) + offset);
                i = end - 1;
            }
            return sb.ToString();
        }
    }
}
