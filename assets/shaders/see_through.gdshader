// Dithered see-through for obstacles (ObstacleFade.cs).
// When the sprite's modulate alpha goes below 1, pixels are cut out in a
// 4x4 checker-like pattern instead of being blended, so the sprite looks
// "grainy" see-through while staying pixel art. alpha 0.5 = half the pixels.
shader_type canvas_item;

// size of one dither dot in screen pixels (the camera zooms in 2x)
uniform float dot_size = 2.0;

const float BAYER[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);

void fragment() {
	float see_through = COLOR.a;
	vec4 tex = texture(TEXTURE, UV);
	COLOR = vec4(tex.rgb * COLOR.rgb, tex.a);
	if (see_through < 0.999) {
		ivec2 cell = ivec2(mod(floor(FRAGCOORD.xy / dot_size), 4.0));
		float threshold = (BAYER[cell.y * 4 + cell.x] + 0.5) / 16.0;
		if (threshold > see_through) {
			discard;
		}
	}
}
