namespace StarsOfDestiny.ShuffleAnimations;

// Roles and frames are native indices. The campaign resolves the role exactly once.
internal readonly record struct ScreenPose(int Game, int Role, int Group, int Frame, int Anchor = 0);
