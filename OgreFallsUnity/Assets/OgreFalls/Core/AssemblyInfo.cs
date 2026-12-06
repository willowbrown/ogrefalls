using System.Runtime.CompilerServices;

// Core's types are internal (as they were in the raylib game); let the Unity side of the game and its editor tools use them.
[assembly: InternalsVisibleTo("OgreFalls.World")]
[assembly: InternalsVisibleTo("OgreFalls.Editor")]
