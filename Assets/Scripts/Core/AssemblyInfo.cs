using System.Runtime.CompilerServices;

// Game state can only be changed inside this assembly, through GameEngine.SubmitAction. Tests are the
// exception, because they need to set up board positions directly.
[assembly: InternalsVisibleTo("Commander.Tests")]
