// Rend le ventilateur de la carte principale, en trois couches :
//   R : lumière neutre   G : lumière de la couleur vive   B : opacité
// La couleur vive est ajoutée par l'appli, donc l'image suit le choix de l'utilisateur.
// gcc -O3 -march=native -ffast-math ventilo.c -o /tmp/ventilo -lm -lpthread && /tmp/ventilo 1200 860 96 sortie.ppm
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <pthread.h>
typedef struct { float x, y, z; } v3;
static inline v3 V(float x, float y, float z) { v3 r = {x, y, z}; return r; }
static inline v3 add(v3 a, v3 b) { return V(a.x + b.x, a.y + b.y, a.z + b.z); }
static inline v3 sub(v3 a, v3 b) { return V(a.x - b.x, a.y - b.y, a.z - b.z); }
static inline v3 mul(v3 a, float k) { return V(a.x * k, a.y * k, a.z * k); }
static inline float dot(v3 a, v3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static inline v3 cross(v3 a, v3 b) { return V(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
static inline float len(v3 a) { return sqrtf(dot(a, a)); }
static inline v3 norm(v3 a) { return mul(a, 1.f / len(a)); }
static inline float maxf(float a, float b) { return a > b ? a : b; }
static inline float minf(float a, float b) { return a < b ? a : b; }
static inline float clampf(float a, float l, float h) { return a < l ? l : a > h ? h : a; }
static inline float smax(float a, float b, float k) { float h = maxf(k - fabsf(a - b), 0) / k; return maxf(a, b) + h * h * k * .25f; }
static inline float smin(float a, float b, float k) { return -smax(-a, -b, k); }

#define PALES 9
enum { RIEN, PALE, MOYEU, CADRE, ANNEAU, COUSSIN };

static float pales(v3 p) {
    float r = sqrtf(p.x * p.x + p.y * p.y);
    float th = atan2f(p.y, p.x);
    float t = clampf((r - .30f) / .62f, 0, 1);
    float balayage = -.62f * t - .28f * t * t;            // la pale se courbe vers l'arrière
    float pas = 6.2831853f / PALES;
    float a = th - balayage;
    a -= pas * floorf(a / pas + .5f);
    float inclinaison = 1.02f - .52f * t;                 // plus plate vers le bout
    float u = a * r, w = p.z;
    float c = cosf(inclinaison), s = sinf(inclinaison);
    float long_ = u * c + w * s, epais = -u * s + w * c;
    epais += .16f * (long_ * long_) * 1.6f - .012f;       // léger creux du profil
    float corde = .235f + .10f * t - .05f * t * t;
    float ep = .0135f + .006f * (1 - t);
    float dx = fabsf(long_) - corde, dy = fabsf(epais) - ep;
    float d = sqrtf(maxf(dx, 0) * maxf(dx, 0) + maxf(dy, 0) * maxf(dy, 0)) + minf(maxf(dx, dy), 0) - .008f;
    d = smax(d, r - .905f, .03f);
    d = maxf(d, .24f - r);
    return d * .62f;
}
static float moyeu(v3 p) {
    float r = sqrtf(p.x * p.x + p.y * p.y);
    float dr = r - .305f, dz = fabsf(p.z) - .20f;
    float d = sqrtf(maxf(dr, 0) * maxf(dr, 0) + maxf(dz, 0) * maxf(dz, 0)) + minf(maxf(dr, dz), 0) - .035f;
    float g = sqrtf((r - .20f) * (r - .20f) + (p.z - .235f) * (p.z - .235f)) - .010f;   // fine rainure
    return smax(d, -g, .01f);
}
static float cadre(v3 p) {
    float qx = fabsf(p.x) - .90f, qy = fabsf(p.y) - .90f;
    float carre = sqrtf(maxf(qx, 0) * maxf(qx, 0) + maxf(qy, 0) * maxf(qy, 0)) + minf(maxf(qx, qy), 0) - .16f;
    float r = sqrtf(p.x * p.x + p.y * p.y);
    float trou = .955f - r;
    float d2 = smax(carre, trou, .03f);
    float dz = fabsf(p.z) - .235f;
    float d = smax(d2, dz, .035f);
    float vx = fabsf(p.x) - .875f, vy = fabsf(p.y) - .875f;
    d = smax(d, .058f - sqrtf(vx * vx + vy * vy), .015f);
    // le corps est évidé entre les deux flasques
    float ev = maxf(fabsf(p.z) - .150f, 1.005f - r);
    return smax(d, -ev, .02f);
}
static float anneau(v3 p) {
    float r = sqrtf(p.x * p.x + p.y * p.y);
    float a = r - .985f, b = p.z - .246f;
    return sqrtf(a * a + b * b) - .017f;
}
static float coussins(v3 p) {
    float vx = fabsf(p.x) - .875f, vy = fabsf(p.y) - .875f;
    float r = sqrtf(vx * vx + vy * vy), z = p.z - .250f;
    float a = r - .092f;
    return sqrtf(a * a + z * z * 2.f) - .020f;
}
static float scene(v3 p, int *m) {
    float d = pales(p); int k = PALE;
    float e = moyeu(p); if (e < d) { d = e; k = MOYEU; }
    e = cadre(p); if (e < d) { d = e; k = CADRE; }
    e = anneau(p); if (e < d) { d = e; k = ANNEAU; }
    e = coussins(p); if (e < d) { d = e; k = COUSSIN; }
    if (m) *m = k;
    return d;
}
static v3 normale(v3 p) {
    const float e = .0009f;
    float a = scene(V(p.x + e, p.y - e, p.z - e), 0), b = scene(V(p.x - e, p.y - e, p.z + e), 0),
          c = scene(V(p.x - e, p.y + e, p.z - e), 0), d = scene(V(p.x + e, p.y + e, p.z + e), 0);
    return norm(V(a - b - c + d, -a - b + c + d, -a + b - c + d));
}
static float marcher(v3 o, v3 d, float tmax, int *m) {
    float t = 0;
    for (int i = 0; i < 170; i++) {
        v3 p = add(o, mul(d, t));
        float h = scene(p, m);
        if (h < .0006f * (1 + t)) return t;
        t += h;
        if (t > tmax) return -1;
    }
    return -1;
}
static inline uint32_t suite(uint32_t *s) { uint32_t x = *s; x ^= x << 13; x ^= x >> 17; x ^= x << 5; return *s = x; }
static inline float al(uint32_t *s) { return (suite(s) >> 8) * (1.f / 16777216.f); }
static float ombre(v3 p, v3 n, v3 cible) {
    v3 l = sub(cible, p); float d = len(l); l = mul(l, 1 / d);
    if (dot(n, l) <= 0) return 0;
    return marcher(add(p, mul(n, .004f)), l, d - .01f, 0) < 0 ? 1 : 0;
}
static inline float ggx(v3 n, v3 v, v3 l, float rug, float f0) {
    v3 h = norm(add(v, l)); float nh = maxf(dot(n, h), 0), nl = maxf(dot(n, l), 0), nv = maxf(dot(n, v), 1e-3f), vh = maxf(dot(v, h), 0);
    float a = rug * rug, a2 = a * a, q = nh * nh * (a2 - 1) + 1;
    float D = a2 / (3.14159f * q * q), k = (rug + 1) * (rug + 1) / 8;
    float G = nl / (nl * (1 - k) + k) * nv / (nv * (1 - k) + k);
    float F = f0 + (1 - f0) * powf(1 - vh, 5);
    return D * G * F / (4 * nv + 1e-3f);
}
static int L, H, N; static float *img;
static void eclairer(v3 p, v3 n, v3 v, int m, uint32_t *s, float *neutre, float *vif) {
    float dif = m == PALE ? .034f : m == MOYEU ? .020f : m == CADRE ? .012f : .010f;
    float rug = m == PALE ? .33f : m == MOYEU ? .27f : m == CADRE ? .42f : .8f, f0 = .045f;
    float a = 0, b = 0;
    { // grande lumière douce, au-dessus et un peu à gauche
        v3 c = V(-1.9f + 1.5f * (al(s) - .5f), 3.0f + .5f * (al(s) - .5f), 2.7f + 1.5f * (al(s) - .5f));
        v3 l = norm(sub(c, p)); float nl = maxf(dot(n, l), 0);
        if (nl > 0 && ombre(p, n, c)) a += 2.7f * (dif * nl + ggx(n, v, l, rug, f0) * .95f);
    }
    { // liseré froid, à droite et derrière
        v3 c = V(3.1f + .5f * (al(s) - .5f), .7f + 1.6f * (al(s) - .5f), -.9f + .6f * (al(s) - .5f));
        v3 l = norm(sub(c, p)); float nl = maxf(dot(n, l), 0);
        if (nl > 0 && ombre(p, n, c)) b += 6.5f * (dif * nl + ggx(n, v, l, rug, f0) * 1.3f);
    }
    { // lumière de la couleur vive, en bas à gauche, très douce
        v3 c = V(-2.4f + 1.2f * (al(s) - .5f), -2.0f + 1.2f * (al(s) - .5f), 1.6f + 1.2f * (al(s) - .5f));
        v3 l = norm(sub(c, p)); float nl = maxf(dot(n, l), 0);
        if (nl > 0 && ombre(p, n, c)) b += 3.2f * (dif * nl + ggx(n, v, l, rug, f0) * 1.2f);
    }
    for (int k = 0; k < 2; k++) { // l'anneau lumineux éclaire l'intérieur
        float t = 6.2831853f * al(s);
        v3 c = V(.960f * cosf(t), .960f * sinf(t), .235f);
        v3 l = sub(c, p); float d2 = dot(l, l); l = mul(l, 1 / sqrtf(d2));
        float nl = maxf(dot(n, l), 0);
        if (nl > 0 && d2 > .0016f && ombre(p, n, c)) b += .95f / (d2 + .05f) * (dif * nl + ggx(n, v, l, rug, f0) * .8f);
    }
    { // ambiance
        float ao = 1; v3 q = add(p, mul(n, .09f)); ao = clampf(scene(q, 0) / .09f * 1.4f, 0, 1);
        a += ao * dif * (.16f + .16f * n.y);
    }
    *neutre = a; *vif = b;
}
static void *ligne(void *arg) {
    int part = (int)(intptr_t)arg;
    v3 oeil = V(-1.62f, .62f, 4.25f), but = V(.02f, -.02f, 0);
    v3 f = norm(sub(but, oeil)), dr = norm(cross(f, V(0, 1, 0))), ha = cross(dr, f);
    float focale = 3.05f;
    for (int y = part; y < H; y += 2) for (int x = 0; x < L; x++) {
        uint32_t s = 2166136261u ^ (uint32_t)(x * 73856093) ^ (uint32_t)(y * 19349663); for (int i = 0; i < 6; i++) suite(&s);
        float A = 0, B = 0, C = 0;
        for (int i = 0; i < N; i++) {
            float px = (2 * (x + al(&s)) - L) / H, py = (H - 2 * (y + al(&s))) / H;
            v3 d = norm(add(add(mul(f, focale), mul(dr, px)), mul(ha, py)));
            v3 o = oeil; float w = 1;
            for (int reb = 0; reb < 2; reb++) {
                int m; float t = marcher(o, d, 9, &m);
                if (t < 0) { if (reb) A += w * (.05f + .22f * maxf(d.y, 0)); break; }
                if (!reb) C += 1;
                v3 p = add(o, mul(d, t));
                if (m == ANNEAU) { B += w * (reb ? 2.6f : 1.9f); break; }
                v3 n = normale(p), v = mul(d, -1); float a, b;
                eclairer(p, n, v, m, &s, &a, &b);
                A += w * a; B += w * b;
                float fr = .05f + .95f * powf(1 - maxf(dot(n, v), 0), 5);
                float poli = m == PALE ? .75f : m == MOYEU ? .9f : .4f;
                w *= fr * poli; if (w < .015f) break;
                v3 r = sub(d, mul(n, 2 * dot(d, n)));
                float g = m == PALE ? .13f : .16f;
                r = norm(add(r, mul(V(al(&s) - .5f, al(&s) - .5f, al(&s) - .5f), g)));
                if (dot(r, n) <= 0) break;
                o = add(p, mul(n, .005f)); d = r;
            }
        }
        float *q = img + 3 * (y * L + x); q[0] = A / N; q[1] = B / N; q[2] = C / N;
    }
    return 0;
}
int main(int c, char **v) {
    L = atoi(v[1]); H = atoi(v[2]); N = atoi(v[3]); img = malloc(sizeof(float) * 3 * L * H);
    pthread_t t[2]; for (int i = 0; i < 2; i++) pthread_create(&t[i], 0, ligne, (void *)(intptr_t)i);
    for (int i = 0; i < 2; i++) pthread_join(t[i], 0);
    FILE *f = fopen(v[4], "wb"); fwrite(img, sizeof(float), 3 * (size_t)L * H, f); fclose(f); return 0;
}
