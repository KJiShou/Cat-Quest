#pragma once
#include <cstdint>

// ABI shared with DesktopPetWidget. Unity is the sole writer of session state.
struct Placement {
    uint32_t screen;
    float x, y;
    int size, alwaysShowTimer;
};
static_assert(sizeof(Placement) == 20, "Placement must match the Unity interop struct");
enum Action {
    Busy,
    Start,
    End,
    Rest,
    Retry,
    Hide,
    Small,
    Medium,
    Large,
    Hover,
    Always,
    Profile,
    Back,
    Confirm,
    Dismiss
};
#ifdef PET_IMPLEMENTATION
#define API extern "C" __declspec(dllexport)
#else
#define API extern "C" __declspec(dllimport)
#endif
API int CQPetOpenV4(Placement *);
API void CQPetClose(Placement *);
API int CQPetTickV4(int action, int revision, int reduced, const char *time, const char *label, Placement *,
                    int rank, int completed, double elapsed, int goal, int greet, int *touch);
