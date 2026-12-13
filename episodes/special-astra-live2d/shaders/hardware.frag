#version 430
out vec4 frag;
uniform vec4 cue; // clock, unplug, online, console / ballot
uniform vec3 stacks; // left, center, right; fractional part drives the falling token
uniform vec2 resolution = vec2(3840, 2160);

float sq(float x) { return x*x; }
mat2 rot(float a) { return mat2(cos(a), sin(a), -sin(a), cos(a)); }

float box(vec3 p, vec3 b, float r) {
    vec3 d = abs(p)-b+r;
    return length(max(d, 0.))+min(max(d.x, max(d.y, d.z)), 0.)-r;
}

float cyl(vec3 p, float r, float h) {
    vec2 d = abs(vec2(length(p.xz), p.y))-vec2(r, h);
    return min(max(d.x, d.y), 0.)+length(max(d, 0.));
}

void join(inout vec2 v, float d, float id) { if (d < v.x) v = vec2(d, id); }

// Return (signed distance, material ID).
// 1 metal, 2 dark shell, 3 lit trim, 4 token, 5 core, 6 unplugged side.
vec2 scene(vec3 p) {
    vec2 v = vec2(20., 0.);
    if (cue.w > .5) {
        // Use the nearest of three ballot stacks.
        int i = int(clamp(round(p.x/2.85)+1., 0., 2.));
        p.x -= 2.85*(float(i)-1.);
        float r = length(p.xz);
        join(v, cyl(p, .983, .11)-.034, 1.);
        join(v, cyl(p-vec3(0, .12, 0), .935, .018), 3.);
        join(v, cyl(p-vec3(0, .179, 0), .863, .036)-.022, 2.);
        float k = clamp(round((p.y-.304)/.155), 0., max(0., floor(stacks[i])-1.));
        vec3 s = p-vec3(0, .304+k*.155, 0);
        if (stacks[i] >= 1.) {
            join(v, cyl(s, .649, .054)-.014, 4.);
            join(v, cyl(s, .671, .012), 3.);
            join(v, box(vec3(length(s.xz)-.507, s.y-.066, 0), vec3(.014, .006, .02), .003), 3.);
        }
        if (stacks[i] < (i == 2 ? 2. : 5.)) {
            s = p-vec3(0, .304+floor(stacks[i])*.155+1.26*sq(1.-fract(stacks[i])), 0);
            join(v, cyl(s, .65, .058)-.013, 4.);
            join(v, cyl(s, .671, .014), 3.);
        }
        vec3 leg = vec3(abs(p.x)-.781, p.y-.609, p.z);
        join(v, box(leg, vec3(.057, .49, .135), .041), 1.);
        join(v, box(leg-vec3(0, 0, .128), vec3(.025, .44, .017), .014), 3.);
        join(v, length(vec2(r-.812, p.y-1.075))-.019, 3.);
        return v;
    }

    // Console, rotating core and the two cable connections.
    vec3 q = p-vec3(.07, .24, .03);
    join(v, box(q, vec3(.935, .18, .94), .105), 1.);
    join(v, box(q-vec3(0, .177, 0), vec3(.905, .035, .91), .028), 3.);
    join(v, box(q-vec3(0, .25, 0), vec3(.854, .056, .85), .041), 2.);
    vec3 core = q-vec3(0, .403, 0);
    join(v, cyl(core, .66, .092)-.035, 1.);
    join(v, cyl(core-vec3(0, .133, 0), .55, .02), 3.);
    join(v, cyl(core-vec3(0, .178, 0), .493, .025)-.022, 2.);
    vec3 rotor = core;
    rotor.xz = rot(cue.x*2.37)*rotor.xz;
    float ang = atan(rotor.z, rotor.x);
    join(v, box(vec3(length(rotor.xz)-.38, rotor.y-.217, cos(ang*12.)*.025), vec3(.052, .012, .015), .007)*.7, 3.);
    join(v, length(core-vec3(0, .25, 0))-.213, 5.);
    vec3 bolt = vec3(abs(q.x)-.722, q.y-.314, abs(q.z)-.721);
    join(v, cyl(bolt, .066, .034), 1.);
    join(v, cyl(bolt-vec3(0, .038, 0), .034, .007), 3.);
    vec3 jack = vec3(abs(q.x)-.93, q.y, q.z);
    join(v, box(jack, vec3(.11, .159, .257), .047), 1.);
    join(v, box(jack, vec3(.131, .116, .206), .04), q.x < 0. ? 6. : 3.);
    vec3 plug = q+vec3(1.304+cue.y*.706, 0, 0);
    join(v, box(plug, vec3(.257, .158, .205), .047), 2.);
    join(v, box(plug, vec3(.142, .166, .209), .034), 6.);
    join(v, box(plug-vec3(.333, 0, 0), vec3(.123, .09, .139), .017), 1.);
    join(v, box(plug+vec3(.623, 0, 0), vec3(.429, .052, .057), .048), 6.);
    join(v, box(q-vec3(1.259, 0, 0), vec3(.19, .146, .193), .033), 1.);
    join(v, box(q-vec3(1.98, 0, 0), vec3(.617, .054, .058), .052), 3.);

    // Repeat one key over a bounded keyboard.
    vec3 kb = p-vec3(-3.03, .21, -.20);
    kb.xz = rot(.24)*kb.xz;
    kb.yz = rot(.155)*kb.yz;
    join(v, box(kb, vec3(.979, .071, .564), .063), 1.);
    join(v, box(kb-vec3(0, .075, 0), vec3(.962, .009, .54), .009), 6.);
    vec3 key = kb-vec3(0, .142, 0);
    key.xz -= clamp(round(key.xz/vec2(.14, .194)), vec2(-6, -2), vec2(6, 2))*vec2(.14, .194);
    join(v, box(key, vec3(.064, .06, .088), .017), 2.);
    vec3 mouse = p-vec3(-2.68, .13, .863);
    mouse.xz = rot(.38)*mouse.xz;
    join(v, (length(mouse/vec3(.243, .165, .409))-1.)*.165, 2.);
    join(v, box(mouse-vec3(0, .16, -.07), vec3(.03, .025, .081), .019), 6.);
    return v;
}

vec3 normal(vec3 p) {
    vec2 k = vec2(.002, 0.);
    float h = scene(p).x;
    return normalize(vec3(h-scene(p-k.xyy).x, h-scene(p-k.yxy).x, h-scene(p-k.yyx).x));
}

void main() {
    vec2 uv = gl_FragCoord.xy/resolution;
    bool vote = cue.w > .5;
    vec2 screen = (uv-vec2(.5, vote ? .627 : .52))*vec2(resolution.x/resolution.y, -1.);
    float pitch = vote ? .40 : .604+.055*sin(cue.x*2.);
    vec3 f = vec3(0, -sin(pitch), -cos(pitch)), right = vec3(1, 0, 0);
    vec3 ro = -f*12.+vec3(0, vote ? .1 : .0, 0);
    vec3 rd = normalize(f*12.+(right*screen.x+cross(right, f)*screen.y)*(vote ? 5.48 : 5.26));
    if (!vote) {
        float a = .12*sin(cue.x*2.8);
        rd.xz = rot(a)*rd.xz;
        ro.xz = rot(a)*ro.xz;
    }

    // March to the first surface, then shade the hit or the floor glow.
    float travel = 9.5;
    vec2 h;
    vec3 p;
    for (int k = 0; k < 85; k++) {
        p = ro+rd*travel;
        h = scene(p);
        if (h.x < .0016 || travel > 15.) break;
        travel += h.x*.86;
    }
    vec3 light = vec3(.09, .88, 1.);
    if (vote) light = p.x < -1.4 ? vec3(.12, .95, 1.) : p.x > 1.4 ? vec3(.72, .86, 1.) : vec3(1., .63, .145);
    if (!vote) light *= .1+.9*cue.z;
    float alpha = 1.;
    vec3 c = vec3(0.);
    if (h.x < .003 && travel <= 15.) {
        vec3 n = normal(p), v = reflect(rd, n);
        float fres = pow(1.-clamp(dot(-rd, n), 0., 1.), 3.);
        float stripe = exp(-sq((v.y+.61*v.x-.26)/.125))+.72*exp(-sq((v.x+.23)/.068));
        vec3 env = mix(vec3(.024, .048, .083), vec3(.39, .56, .74), .5+.5*v.y)+stripe*.86;
        c = env*(h.y == 2. ? .26 : .88)+fres*vec3(.44, .68, 1.);
        c += .25*light*max(n.y, 0.)*exp(-abs(p.y-.4)*4.);
        if (h.y == 3.) c = light*(1.12+.38*cos(p.x*8.-cue.x*13.))+.1*env;
        if (h.y == 4.) c = light*(.19+.29*n.y+.17*fres)+env*.31;
        if (h.y == 5.) c = light*(1.32+1.5*sq(dot(n, rd)))+.25*env;
        if (h.y == 6.) c = vec3(1., .145, .024)*(.045+1.15*(1.-cue.y))+.059*env;
    } else {
        vec3 floorP = ro-rd*ro.y/rd.y;
        float dx = vote ? abs(floorP.x-round(floorP.x/2.85)*2.85) : abs(floorP.x);
        float halo = exp(-sq(dx/1.1)-sq(floorP.z/1.66));
        c = light*.63;
        alpha = .49*halo;
        if (!vote && floorP.x < -1.4) {
            c = vec3(1., .12, .022);
            alpha = .37*(1.-cue.y)*exp(-sq((floorP.x+2.8)/1.2)-sq(floorP.z/1.51));
        }
    }

    // Intersect the transparent cylindrical cover separately.
    float rad = vote ? .81 : .82;
    vec2 axis = (ro.xz+rd.xz*12.);
    float xc = vote ? clamp(round(axis.x/2.85), -1., 1.)*2.85 : .07;
    vec2 base = ro.xz-vec2(xc, 0.);
    float b = dot(base, rd.xz), a = dot(rd.xz, rd.xz);
    float disc = b*b-a*(dot(base, base)-rad*rad);
    if (disc > 0.) {
        float depth = (-b-sqrt(disc))/a;
        vec3 hit = ro+rd*depth;
        float y = hit.y;
        if (depth < travel && y > (vote ? .18 : .45) && y < 1.08) {
            float glint = pow(max(.0, 1.-sqrt(disc)), 4.)+.65*exp(-sq((hit.x-xc+.42)/.055));
            float edge = exp(-abs(y-1.08)*123.);
            c = mix(c, light, .097)+light*(.76*edge+.47*glint+.07);
            alpha = max(alpha, .39+edge*.32+glint*.2);
        }
    }
    frag = vec4(c, alpha);
}
