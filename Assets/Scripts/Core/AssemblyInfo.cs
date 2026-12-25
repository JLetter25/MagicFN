using System.Runtime.CompilerServices;

// Game state can only be changed inside this assembly, through GameEngine.SubmitAction. Tests are the
// exception, because they need to set up board positions directly, and so are the tools, which use the same checks.
[assembly: InternalsVisibleTo("Commander.Tests")]
[assembly: InternalsVisibleTo("Commander.Tools")]
