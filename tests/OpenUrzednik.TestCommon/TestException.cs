using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.TestCommon;

[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A test exception is always made with its message; OpenUrzednikException takes a code and a message, never neither.")]
public class TestException(string message) : OpenUrzednikException(TestError.ErrorCode, message);
