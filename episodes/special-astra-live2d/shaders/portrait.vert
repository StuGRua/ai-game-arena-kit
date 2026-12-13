#version 430

in vec2 coord;
uniform vec4 avatar;  // anchor x/y, width, opacity
uniform vec4 pose;    // seconds, yaw, nod, gaze
uniform float tilt;
out vec2 uv;
out float depth;
out vec3 surface;

float blob(vec2 p, vec2 radius) {
    vec2 d = p / radius;
    return exp(-dot(d, d));
}

void main() {
    uv = coord;
    float t = pose.x;
    vec2 p = uv * vec2(864, 1152) - vec2(432, 421);

    // Approximate depth in the original, uncropped artwork.
    float face = blob(p + vec2(0, 70), vec2(182, 184));
    float fringe = blob(p + vec2(0, 165), vec2(234, 181));
    float nose = blob(p, vec2(48, 52));
    float body = blob(p - vec2(0, 292), vec2(243, 231));
    float wing = smoothstep(227., 360., abs(p.x)) * smoothstep(0., 109., p.y);
    float hair = smoothstep(125., 211., abs(p.x)) * smoothstep(-127., 100., p.y);
    float z = face * 79. + fringe * 65. + nose * 15. + body * 85. - wing * 117.;

    float breath = sin(t * 2.62);
    float yaw = pose.y;
    float nod = pose.z;
    p.x += yaw * (z - 52.) + hair * 6. * sin(2.35 * t + .012 * p.y);
    p.x *= 1. - .5 * yaw * yaw;
    p.y += nod * (z - 60.) + 4. * sin(t * 1.31) + 3. * breath + wing * 7. * sin(t * 2.37);
    p.y -= body * 6. * breath;
    p.x += sin(t * 1.8) * 2. * face;

    // Fade out head rotation towards the shoulders and sides.
    float turn = tilt * (1. - smoothstep(90., 260., p.y))
                      * (1. - smoothstep(162., 376., abs(p.x)));
    mat2 rotation = mat2(cos(turn), sin(turn), -sin(turn), cos(turn));
    p = rotation * (p - vec2(0, 91)) + vec2(0, 91);

    surface = vec3(p, z);
    depth = z * .01;
    vec2 pt = avatar.xy + vec2(p.x, p.y + 3.) * avatar.z / 864.;
    gl_Position = vec4(pt / vec2(960, 540) - 1., 0., 1.);
}
