// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Turtle.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Parses the RDF Turtle metadata of AFF4 images.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Aaru.Images;

public sealed partial class Aff4
{
    /// <summary>Parses RDF Turtle into subjects, each with its predicates and their objects</summary>
    /// <remarks>
    ///     Covers what AFF4 writers produce: prefixes, base, predicate and object lists, blank node property lists,
    ///     collections, literals with datatypes or languages, numbers and booleans. Datatypes and languages are
    ///     dropped, objects are kept as their IRI or lexical value.
    /// </remarks>
    sealed class TurtleParser
    {
        readonly Dictionary<string, string>                             _prefixes = new(StringComparer.Ordinal);
        readonly string                                                 _text;
        readonly Dictionary<string, Dictionary<string, List<string>>> _triples = new(StringComparer.Ordinal);
        string                                                          _base     = "";
        int                                                             _blankNodes;
        int                                                             _position;

        TurtleParser(string text) => _text = text;

        /// <summary>Parses a Turtle document</summary>
        /// <returns>Triples by subject and predicate, or <c>null</c> if the document is malformed</returns>
        public static Dictionary<string, Dictionary<string, List<string>>> Parse(string text)
        {
            TurtleParser parser = new(text);

            try
            {
                parser.ParseDocument();
            }
            catch(FormatException)
            {
                return null;
            }

            return parser._triples;
        }

        void ParseDocument()
        {
            while(true)
            {
                SkipWhitespace();

                if(_position >= _text.Length) return;

                if(TryKeyword("@prefix", false))
                {
                    ParsePrefix();
                    Expect('.');

                    continue;
                }

                if(TryKeyword("@base", false))
                {
                    _base = ParseIri();
                    Expect('.');

                    continue;
                }

                if(TryKeyword("PREFIX", true))
                {
                    ParsePrefix();

                    continue;
                }

                if(TryKeyword("BASE", true))
                {
                    _base = ParseIri();

                    continue;
                }

                string subject;

                if(Peek() == '[')
                {
                    subject = ParseBlankNodePropertyList();
                    SkipWhitespace();

                    // A blank node alone is a complete statement
                    if(Peek() == '.')
                    {
                        _position++;

                        continue;
                    }
                }
                else
                    subject = ParseResource();

                ParsePredicateObjectList(subject);
                Expect('.');
            }
        }

        void ParsePrefix()
        {
            SkipWhitespace();
            int start = _position;

            while(_position < _text.Length && _text[_position] != ':') _position++;

            if(_position >= _text.Length) throw new FormatException();

            string prefix = _text[start.._position].Trim();
            _position++;
            _prefixes[prefix] = ParseIri();
        }

        void ParsePredicateObjectList(string subject)
        {
            while(true)
            {
                SkipWhitespace();
                char c = Peek();

                // Predicate lists can end with a semicolon
                if(c is '.' or ']') return;

                string predicate = TryKeyword("a", false) ? RDF_TYPE : ParseResource();

                while(true)
                {
                    string value = ParseObject();
                    Add(subject, predicate, value);
                    SkipWhitespace();

                    if(Peek() != ',') break;

                    _position++;
                }

                SkipWhitespace();

                if(Peek() != ';') return;

                while(Peek() == ';')
                {
                    _position++;
                    SkipWhitespace();
                }
            }
        }

        string ParseObject()
        {
            SkipWhitespace();

            switch(Peek())
            {
                case '"':
                case '\'':
                    string literal = ParseString();

                    // Language tag or datatype, both dropped
                    if(Peek() == '@')
                    {
                        _position++;

                        while(_position < _text.Length && (char.IsAsciiLetterOrDigit(_text[_position]) ||
                                                           _text[_position] == '-'))
                            _position++;
                    }
                    else if(Peek() == '^' && _position + 1 < _text.Length && _text[_position + 1] == '^')
                    {
                        _position += 2;
                        ParseResource();
                    }

                    return literal;
                case '[':
                    return ParseBlankNodePropertyList();
                case '(':
                    _position++;
                    string collection = NewBlankNode();

                    while(true)
                    {
                        SkipWhitespace();

                        if(Peek() == ')')
                        {
                            _position++;

                            return collection;
                        }

                        Add(collection, "", ParseObject());
                    }
                default:
                    char c = Peek();

                    if(char.IsAsciiDigit(c) || c is '+' or '-' || c == '.' && _position + 1 < _text.Length &&
                       char.IsAsciiDigit(_text[_position + 1]))
                        return ParseNumber();

                    if(TryKeyword("true", false)) return "true";

                    if(TryKeyword("false", false)) return "false";

                    return ParseResource();
            }
        }

        string ParseBlankNodePropertyList()
        {
            Expect('[');
            string node = NewBlankNode();
            ParsePredicateObjectList(node);
            Expect(']');

            return node;
        }

        string NewBlankNode() => "_:b" + (_blankNodes++).ToString(CultureInfo.InvariantCulture);

        /// <summary>Parses an IRI, a prefixed name or a blank node label</summary>
        string ParseResource()
        {
            SkipWhitespace();

            if(Peek() == '<') return ParseIri();

            int start = _position;

            while(_position < _text.Length && !char.IsWhiteSpace(_text[_position]) &&
                  _text[_position] is not (';' or ',' or '(' or ')' or '[' or ']' or '<' or '"' or '\'' or '^'))
            {
                if(_text[_position] == '\\') _position++;

                _position++;
            }

            // A final period ends the statement, it is not part of the name
            while(_position > start && _text[_position - 1] == '.') _position--;

            if(_position == start) throw new FormatException();

            string name = _text[start.._position];

            if(name.StartsWith("_:", StringComparison.Ordinal)) return name;

            int colon = name.IndexOf(':');

            if(colon < 0 || !_prefixes.TryGetValue(name[..colon], out string iri)) throw new FormatException();

            return iri + name[(colon + 1)..].Replace("\\", "");
        }

        string ParseIri()
        {
            SkipWhitespace();
            Expect('<');
            int end = _text.IndexOf('>', _position);

            if(end < 0) throw new FormatException();

            string iri = _text[_position..end];
            _position = end + 1;

            // Relative IRIs are resolved against the base by concatenation, which is enough for AFF4
            return iri.Contains(':') ? iri : _base + iri;
        }

        string ParseString()
        {
            char quote = _text[_position];
            bool longString = _position + 2 < _text.Length && _text[_position + 1] == quote &&
                              _text[_position + 2] == quote;

            _position += longString ? 3 : 1;

            StringBuilder sb = new();

            while(true)
            {
                if(_position >= _text.Length) throw new FormatException();

                char c = _text[_position];

                if(c == quote)
                {
                    if(!longString)
                    {
                        _position++;

                        return sb.ToString();
                    }

                    if(_position + 2 < _text.Length && _text[_position + 1] == quote && _text[_position + 2] == quote)
                    {
                        _position += 3;

                        return sb.ToString();
                    }
                }

                if(c == '\\' && _position + 1 < _text.Length)
                {
                    _position++;
                    c = _text[_position];

                    switch(c)
                    {
                        case 't':
                            sb.Append('\t');

                            break;
                        case 'n':
                            sb.Append('\n');

                            break;
                        case 'r':
                            sb.Append('\r');

                            break;
                        case 'b':
                            sb.Append('\b');

                            break;
                        case 'f':
                            sb.Append('\f');

                            break;
                        case 'u' or 'U':
                            int digits = c == 'u' ? 4 : 8;

                            if(_position + digits >= _text.Length ||
                               !int.TryParse(_text.AsSpan(_position + 1, digits),
                                             NumberStyles.HexNumber,
                                             CultureInfo.InvariantCulture,
                                             out int codePoint))
                                throw new FormatException();

                            sb.Append(char.ConvertFromUtf32(codePoint));
                            _position += digits;

                            break;
                        default:
                            sb.Append(c);

                            break;
                    }

                    _position++;

                    continue;
                }

                sb.Append(c);
                _position++;
            }
        }

        string ParseNumber()
        {
            int start = _position;

            if(_text[_position] is '+' or '-') _position++;

            while(_position < _text.Length &&
                  (char.IsAsciiDigit(_text[_position]) || _text[_position] is 'e' or 'E' or '+' or '-' ||
                   _text[_position] == '.' && _position + 1 < _text.Length && char.IsAsciiDigit(_text[_position + 1])))
                _position++;

            return _text[start.._position];
        }

        /// <summary>Consumes a keyword if it comes next, followed by whitespace or a delimiter</summary>
        bool TryKeyword(string keyword, bool ignoreCase)
        {
            SkipWhitespace();

            if(_position + keyword.Length > _text.Length ||
               string.Compare(_text, _position, keyword, 0, keyword.Length,
                              ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) != 0)
                return false;

            int next = _position + keyword.Length;

            if(next < _text.Length && !char.IsWhiteSpace(_text[next]) && _text[next] is not ('<' or '[' or '"'))
                return false;

            _position = next;

            return true;
        }

        void Expect(char c)
        {
            SkipWhitespace();

            if(Peek() != c) throw new FormatException();

            _position++;
        }

        char Peek() => _position < _text.Length ? _text[_position] : '\0';

        void SkipWhitespace()
        {
            while(_position < _text.Length)
            {
                char c = _text[_position];

                if(c == '#')
                {
                    while(_position < _text.Length && _text[_position] != '\n') _position++;

                    continue;
                }

                if(!char.IsWhiteSpace(c)) return;

                _position++;
            }
        }

        void Add(string subject, string predicate, string value)
        {
            if(!_triples.TryGetValue(subject, out Dictionary<string, List<string>> predicates))
            {
                predicates         = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                _triples[subject] = predicates;
            }

            if(!predicates.TryGetValue(predicate, out List<string> values))
            {
                values                = [];
                predicates[predicate] = values;
            }

            values.Add(value);
        }
    }
}