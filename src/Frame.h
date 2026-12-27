#pragma once
// Logical source coordinates are in points, with the origin at top left.
// Only the final conversion to a screen buffer uses backing pixels.
#include <stdbool.h>

typedef struct { double x, y; } SFPoint;
typedef struct { double w, h; } SFSize;
typedef struct { double x, y, w, h; } SFRect;
typedef struct { SFRect box; bool whole; } SFSelection;
typedef struct {
    SFSize size;
    SFSelection draft, published;
    bool hasImage, open, hidden;
} SFSession;

SFRect SFFit(SFSize source, SFRect bounds);
SFSelection SFWhole(SFSize source);
SFPoint SFCenter(SFRect rect);
SFSelection SFFrame(SFSize source, SFPoint center, double width);
SFSelection SFResize(SFSize source, SFPoint fixed, SFPoint cursor, int sx, int sy);
SFRect SFPixels(SFSize source, SFRect box, SFSize pixels);
SFRect SFWindowArea(SFRect content, double scale, double fit, SFSize pixels, SFSize *logical);
SFRect SFOnDisplay(SFSize source, SFRect box, SFRect desktop);
double SFGain(SFSize source, SFSelection frame);
void SFReset(SFSession *s, SFSize size, bool whole, double width);
void SFEdit(SFSession *s, SFSelection next, bool commit);
void SFOpen(SFSession *s);
void SFHide(SFSession *s);
void SFShow(SFSession *s);
bool SFVisible(const SFSession *s);
