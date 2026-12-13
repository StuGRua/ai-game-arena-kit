#version 430

uniform sampler2D rest, talk, smiling, reaction;
uniform vec4 avatar, pose;
uniform vec3 express;  // mouth envelope, blink, reaction weight
uniform float scan;
in vec2 uv;
in vec3 surface;
in float depth;
out vec4 frag;

float sq(float x) { return x * x; }
float lum(vec3 v) { return dot(v, vec3(.24, .64, .12)); }
float matte(vec2 p) { return texture(rest, p).a; }

void main() {
    vec2 p = uv * vec2(864, 1152);
    vec2 eye = vec2(abs(p.x - 432.) - 57., p.y - 378.);
    float zone = 1. - smoothstep(.57, 1., length(eye / vec2(54, 40)));
    float mood = express.z;
    float blink = express.y;
    vec2 u = uv;
    u.x -= zone * pose.w * (1. - blink) * .003;

    // Keep a stable silhouette while changing only the face, lips and eyes.
    float alpha = matte(uv);
    if (alpha < .015) discard;
    vec3 color = texture(rest, u).rgb;
    vec2 lips = p - vec2(432, 457);
    float mouth = 1. - smoothstep(.66, 1., length(lips / vec2(51, 32)));
    float mask = 1. - smoothstep(.84, 1.14, length((p - vec2(432, 398)) / vec2(146, 140)));
    color = mix(color, texture(reaction, u).rgb, mask * mood);
    float opening = express.x * (1. - mood * .21);
    vec2 v = uv;
    v.y += (1. - opening) * lips.y * .93 / 1152.;
    color = mix(color, texture(talk, v).rgb, mouth * opening);
    color = mix(color, texture(smiling, uv).rgb, zone * blink);

    vec3 normal = normalize(cross(dFdx(surface), dFdy(surface)));
    vec2 h = vec2(.003, .002);
    float rim = max(0., 1. - .25 * (matte(uv + h) + matte(uv - h)
                    + matte(uv + vec2(h.x, -h.y)) + matte(uv + vec2(-h.x, h.y))));
    vec3 key = mix(vec3(1., .63, .40), vec3(.27, .73, 1.), smoothstep(.32, .62, uv.x));
    color *= .984 + normal.x * (.057 + .088 * sin(pose.x * 1.48)) + .026 * depth;
    color += key * (.52 * rim + .143 * pow(1. - abs(normal.z), 1.2)) * (.89 + .32 * sin(pose.x * 2.1));

    // Cat ears and headset LEDs share the same breathing cycle.
    vec2 ear = vec2(abs(p.x - 432.), p.y);
    float pulse = .62 + .35 * sin(3.8 * pose.x);
    vec3 led = mix(vec3(1., .22, .019), vec3(.014, .93, 1.), step(432., p.x));
    float halo = exp(-sq(length((ear - vec2(103, 162)) / vec2(31, 24))))
               + exp(-sq(length((ear - vec2(177, 382)) / vec2(12, 49))));
    color += led * pulse * halo * .46;
    color += .068 * exp(-sq((p.x + .44 * p.y - 700. - 121. * sin(pose.x * 2.)) / 14.))
                  * smoothstep(.5, .85, lum(color));
    alpha *= 1. - smoothstep(755., 850., p.y);
    alpha *= smoothstep(0., .096, uv.x) * smoothstep(0., .096, 1. - uv.x);

    // Cyan-to-gold sweep follows the depth field and fades over the face.
    if (scan > -1.) {
        float d = uv.x + .14 * uv.y - scan;
        float band = exp(-sq(d * 2.75)) * (1. - .64 * mask);
        vec2 g = vec2(uv.x, uv.y * 1.33) * 27. + depth * .93;
        vec3 f = vec3(g, g.x + g.y);
        vec3 a = abs(fract(f - .5) - .5) / max(vec3(.001), fwidth(f));
        float line = 1. - smoothstep(.5, 1.6, min(a.x, min(a.y, a.z)));
        vec3 hue = mix(vec3(.09, .94, 1.), vec3(1., .71, .19), smoothstep(-.12, .12, d));
        float node = 1. - smoothstep(.045, .10, length(fract(g) - .5));
        vec3 mesh = vec3(.012, .11, .21) + hue * (line + .77 * node) + .34 * color;
        color = mix(color, mesh, band * .94)
              + vec3(.31, .74, 1.) * exp(-sq(d * 81.)) * (1. - .84 * mask);
    }
    frag = vec4(color, alpha * avatar.w);
}
