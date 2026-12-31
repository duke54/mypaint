using System;
using System.Numerics;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects;

/// <summary>
/// Puts the image on the surface of a three-dimensional object.
/// </summary>
public sealed class Shape3DEffect (IServiceProvider services) : OptionsEffect<Shape3DEffect.Shape3DData> (services)
{
	private readonly ILivePreview live_preview = services.GetService<ILivePreview> ();

	public override string Icon => Resources.Icons.EffectsRenderShape3D;

	public override string Name => Translations.GetString ("3D Shape");

	public override string EffectMenuCategory => Translations.GetString ("Render");

	/// <summary>
	/// The point of the object that is hit by a ray.
	/// </summary>
	/// <param name="Texture">The position on the image. Both values are from 0 to 1.</param>
	private readonly record struct Hit (float Distance, Vector3 Normal, Vector2 Texture);

	protected override void Render (ImageSurface source, ImageSurface destination, RectangleI area)
	{
		// The distance between the camera and the center of the object, whose radius is 1
		const float CAMERA_DISTANCE = 5;

		RectangleI bounds = live_preview.RenderBounds;
		int width = source.Width;
		int height = source.Height;
		float centerX = (float) (bounds.Left + bounds.Width * (1 + Data.Center.Horizontal) / 2);
		float centerY = (float) (bounds.Top + bounds.Height * (1 + Data.Center.Vertical) / 2);
		float scale = 2 / (Math.Min (bounds.Width, bounds.Height) * Data.Size / 100f);

		Matrix4x4 rotation = Matrix4x4.CreateRotationY (ToRadians (Data.Turn)) * Matrix4x4.CreateRotationX (ToRadians (Data.Tilt)) * Matrix4x4.CreateRotationZ (ToRadians (Data.Roll));

		// Instead of turning the object, the camera and the light are turned in the opposite direction.
		Matrix4x4 inverse = Matrix4x4.Transpose (rotation);
		double lightAngle = Data.LightAngle.ToRadians ().Radians;
		Vector3 light = Vector3.Normalize (new ((float) Math.Cos (lightAngle), (float) -Math.Sin (lightAngle), -0.8f));
		Vector3 objectLight = Vector3.TransformNormal (light, inverse);
		float shading = Data.Shading / 100f;
		float gloss = Data.Gloss / 100f;
		int quality = Data.Quality;
		int repeat = Data.Repeat;
		Vector3 camera = new (0, 0, -CAMERA_DISTANCE);
		Vector3 objectCamera = Vector3.Transform (camera, inverse);

		// All objects fit into a sphere with the radius 1.25, which looks larger because of the perspective.
		float maximumRadius = 1.3f + scale;

		PixelRows.Render (source, destination, area, 1, (y, sourceRow, destinationRow) => {

			ReadOnlySpan<ColorBgra> data = source.GetReadOnlyPixelData ();
			Span<ColorBgra> samples = stackalloc ColorBgra[quality * quality];

			for (int i = 0; i < sourceRow.Length; i++) {

				float distanceX = (area.Left + i + 0.5f - centerX) * scale;
				float distanceY = (y + 0.5f - centerY) * scale;
				if (distanceX * distanceX + distanceY * distanceY > maximumRadius * maximumRadius) {
					destinationRow[i] = Data.KeepImage ? sourceRow[i] : ColorBgra.Transparent;
					continue;
				}

				for (int j = 0; j < samples.Length; j++) {
					float x = (area.Left + i + (j % quality + 0.5f) / quality - centerX) * scale;
					float sampleY = (y + (j / quality + 0.5f) / quality - centerY) * scale;
					Vector3 direction = Vector3.Normalize (new Vector3 (x, sampleY, 0) - camera);
					samples[j] = GetColor (data, Vector3.TransformNormal (direction, inverse));
				}

				ColorBgra color = ColorBgra.Blend (samples);
				destinationRow[i] = Data.KeepImage ? color.DrawnOn (sourceRow[i]) : color;
			}
		});

		ColorBgra GetColor (ReadOnlySpan<ColorBgra> data, Vector3 direction)
		{
			if (FindHit (Data.Shape, objectCamera, direction) is not Hit hit)
				return ColorBgra.Transparent;

			float u = hit.Texture.X * repeat;
			float v = hit.Texture.Y * repeat;
			u -= MathF.Floor (u);
			v -= MathF.Floor (v);

			ColorBgra texture = source.GetBilinearSampleClamped (
				data, width, height,
				bounds.Left + u * (bounds.Width - 1),
				bounds.Top + v * (bounds.Height - 1));

			float brightness = 1 - shading + shading * (0.25f + 1.05f * Math.Max (0, Vector3.Dot (hit.Normal, objectLight)));

			// The reflection of the light source
			Vector3 reflected = Vector3.Reflect (direction, hit.Normal);
			float reflection = Math.Max (0, Vector3.Dot (reflected, objectLight));
			float power8 = reflection * reflection * reflection * reflection;
			power8 *= power8;
			float highlight = gloss * power8 * power8 * power8 * texture.A;

			return ColorBgra.FromBgraClamped (
				Math.Min (texture.A, texture.B * brightness + highlight) + 0.5f,
				Math.Min (texture.A, texture.G * brightness + highlight) + 0.5f,
				Math.Min (texture.A, texture.R * brightness + highlight) + 0.5f,
				texture.A);
		}

		static float ToRadians (int degrees) => degrees * MathF.PI / 180;
	}

	private static Hit? FindHit (Shape3D shape, Vector3 origin, Vector3 direction)
	{
		switch (shape) {
			case Shape3D.Sphere: {
					if (FindRoot (Vector3.Dot (direction, direction), Vector3.Dot (origin, direction), origin.LengthSquared () - 1) is not float distance)
						return null;
					Vector3 point = origin + distance * direction;
					return new (distance, point, new (GetTurn (point), 0.5f + MathF.Asin (Math.Clamp (point.Y, -1, 1)) / MathF.PI));
				}

			case Shape3D.Cube: {
					const float SIZE = 0.72f;
					Vector3 first = (new Vector3 (-SIZE) - origin) / direction;
					Vector3 second = (new Vector3 (SIZE) - origin) / direction;
					Vector3 entries = Vector3.Min (first, second);
					Vector3 exits = Vector3.Max (first, second);
					float distance = Math.Max (entries.X, Math.Max (entries.Y, entries.Z));
					if (distance < 0 || distance > Math.Min (exits.X, Math.Min (exits.Y, exits.Z)))
						return null;

					Vector3 point = (origin + distance * direction) / SIZE;
					(Vector3 normal, float u, float v) =
						distance == entries.X ? (new Vector3 (-MathF.Sign (direction.X), 0, 0), point.Z * MathF.Sign (-direction.X), point.Y) :
						distance == entries.Y ? (new Vector3 (0, -MathF.Sign (direction.Y), 0), point.X, point.Z * MathF.Sign (direction.Y)) :
						(new Vector3 (0, 0, -MathF.Sign (direction.Z)), point.X * MathF.Sign (direction.Z), point.Y);
					return new (distance, normal, new ((u + 1) / 2, (v + 1) / 2));
				}

			case Shape3D.Cylinder: {
					const float RADIUS = 0.7f;
					const float HALF_HEIGHT = 0.8f;
					Hit? result = null;

					if (FindRoot (direction.X * direction.X + direction.Z * direction.Z, origin.X * direction.X + origin.Z * direction.Z, origin.X * origin.X + origin.Z * origin.Z - RADIUS * RADIUS) is float distance) {
						Vector3 point = origin + distance * direction;
						if (Math.Abs (point.Y) <= HALF_HEIGHT)
							result = new (distance, new (point.X / RADIUS, 0, point.Z / RADIUS), new (GetTurn (point), (point.Y / HALF_HEIGHT + 1) / 2));
					}

					return GetNearest (result, FindDisc (origin, direction, -MathF.Sign (direction.Y) * HALF_HEIGHT, RADIUS));
				}

			default: {
					// The tip of the cone is at the top.
					const float RADIUS = 0.8f;
					const float HALF_HEIGHT = 0.85f;
					const float SLOPE = RADIUS / (2 * HALF_HEIGHT);
					Hit? result = null;

					float height = origin.Y + HALF_HEIGHT;
					float a = direction.X * direction.X + direction.Z * direction.Z - SLOPE * SLOPE * direction.Y * direction.Y;
					float b = origin.X * direction.X + origin.Z * direction.Z - SLOPE * SLOPE * height * direction.Y;
					float c = origin.X * origin.X + origin.Z * origin.Z - SLOPE * SLOPE * height * height;

					float discriminant = b * b - a * c;
					if (discriminant >= 0 && a != 0) {
						float root = MathF.Sqrt (discriminant);
						foreach (float distance in new[] { (-b - root) / a, (-b + root) / a }) {
							Vector3 point = origin + distance * direction;
							if (distance <= 0 || Math.Abs (point.Y) > HALF_HEIGHT)
								continue;
							float radius = MathF.Max (1e-6f, MathF.Sqrt (point.X * point.X + point.Z * point.Z));
							Vector3 normal = Vector3.Normalize (new (point.X / radius, -SLOPE, point.Z / radius));
							result = GetNearest (result, new Hit (distance, normal, new (GetTurn (point), (point.Y / HALF_HEIGHT + 1) / 2)));
						}
					}

					return GetNearest (result, FindDisc (origin, direction, HALF_HEIGHT, RADIUS));
				}
		}
	}

	private static Hit? GetNearest (Hit? a, Hit? b)
		=> a is null || (b is not null && b.Value.Distance < a.Value.Distance) ? b : a;

	/// <summary>
	/// Finds the point on the flat side of a cylinder or a cone.
	/// </summary>
	private static Hit? FindDisc (Vector3 origin, Vector3 direction, float y, float radius)
	{
		if (direction.Y == 0)
			return null;

		float distance = (y - origin.Y) / direction.Y;
		Vector3 point = origin + distance * direction;
		if (distance <= 0 || point.X * point.X + point.Z * point.Z > radius * radius)
			return null;

		return new (distance, new (0, MathF.Sign (y), 0), new ((point.X / radius + 1) / 2, (point.Z / radius + 1) / 2));
	}

	/// <summary>
	/// Returns the direction of a point around the vertical axis. The middle of the image is at the front.
	/// </summary>
	private static float GetTurn (Vector3 point)
		=> 0.5f + MathF.Atan2 (point.X, -point.Z) / (2 * MathF.PI);

	/// <summary>
	/// Returns the smaller solution of ax² + 2bx + c = 0, if it is positive.
	/// </summary>
	private static float? FindRoot (float a, float b, float c)
	{
		float discriminant = b * b - a * c;
		if (discriminant < 0 || a == 0)
			return null;
		float result = (-b - MathF.Sqrt (discriminant)) / a;
		return result > 0 ? result : null;
	}

	public enum Shape3D
	{
		Sphere,
		Cube,
		Cylinder,
		Cone,
	}

	public sealed class Shape3DData : EffectData
	{
		[Caption ("Shape")]
		public Shape3D Shape { get; set; } = Shape3D.Sphere;

		[Caption ("Size")]
		[MinimumValue (5), MaximumValue (200)]
		public int Size { get; set; } = 90;

		[Caption ("Center")]
		public CenterOffset<double> Center { get; set; }

		[Caption ("Turn")]
		[MinimumValue (-180), MaximumValue (180)]
		public int Turn { get; set; } = 30;

		[Caption ("Tilt")]
		[MinimumValue (-180), MaximumValue (180)]
		public int Tilt { get; set; } = -20;

		[Caption ("Roll")]
		[MinimumValue (-180), MaximumValue (180)]
		public int Roll { get; set; } = 0;

		[Caption ("Repeat the Image")]
		[MinimumValue (1), MaximumValue (10)]
		public int Repeat { get; set; } = 1;

		[Caption ("Light Angle")]
		public DegreesAngle LightAngle { get; set; } = new (135);

		[Caption ("Shading")]
		[MinimumValue (0), MaximumValue (100)]
		public int Shading { get; set; } = 80;

		[Caption ("Gloss")]
		[MinimumValue (0), MaximumValue (100)]
		public int Gloss { get; set; } = 25;

		[Caption ("Draw on the Image")]
		public bool KeepImage { get; set; } = false;

		[Caption ("Quality")]
		[MinimumValue (1), MaximumValue (4)]
		public int Quality { get; set; } = 2;
	}
}
