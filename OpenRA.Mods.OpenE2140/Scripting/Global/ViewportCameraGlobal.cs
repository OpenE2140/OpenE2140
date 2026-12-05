#region Copyright & License Information

/*
 * Copyright (c) The OpenE2140 Developers and Contributors
 * This file is part of OpenE2140, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

using System.Numerics;
using Eluant;
using OpenRA.Scripting;

namespace OpenRA.Mods.OpenE2140.Scripting;

[ScriptGlobal("ViewportCamera")]
public class ViewportCameraGlobal : ScriptGlobal
{
	private Func<Vector2?>? activeProvider;

	public ViewportCameraGlobal(ScriptContext context)
		: base(context)
	{
	}

	[Desc("Moves the camera along a path defined by an array of CPos cells. " +
		"Speed is in cells per second and smoothing is in cells. If smoothing is greater than 0, the corners " +
		"of the path are rounded with a quadratic arc whose radius is up to the smoothing " +
		"value. When loop is true the path is treated as a closed loop; " +
		"otherwise movement stops at the last waypoint and the provider is released automatically.")]
	public void Move(CPos[] path, double speed, double smoothing, bool loop = false)
	{
		if (path == null || path.Length < 2)
			throw new LuaException("ViewportCamera.Move requires at least two waypoints.");

		if (speed <= 0)
			throw new LuaException("ViewportCamera.Move speed must be greater than zero.");

		if (smoothing < 0)
			throw new LuaException("ViewportCamera.Move smoothing must be non-negative.");

		const int WorldUnitsPerCell = 1024;
		var speedWorldUnits = speed * WorldUnitsPerCell;
		var world = this.Context.World;
		var viewport = this.Context.WorldRenderer.Viewport;
		var waypoints = path.Select(world.Map.CenterOfCell).ToArray();

		var points = waypoints.Select(w => new Vector2(w.X, w.Y)).ToArray();
		var loopPath = loop;
		var smoothingRadius = smoothing * WorldUnitsPerCell;
		var hasSmoothing = smoothingRadius > double.Epsilon;

		var cornerEntries = new Vector2?[points.Length];
		var cornerExits = new Vector2?[points.Length];

		if (hasSmoothing)
		{
			for (var i = 0; i < points.Length; i++)
			{
				var prevIndex = loopPath ? (i - 1 + points.Length) % points.Length : i - 1;
				var nextIndex = loopPath ? (i + 1) % points.Length : i + 1;

				if (prevIndex < 0 || nextIndex >= points.Length)
					continue;

				var inVec = points[i] - points[prevIndex];
				var outVec = points[nextIndex] - points[i];
				var inLen = inVec.Length();
				var outLen = outVec.Length();

				if (inLen < float.Epsilon || outLen < float.Epsilon)
					continue;

				var rIn = Math.Min(smoothingRadius, inLen / 2.0);
				var rOut = Math.Min(smoothingRadius, outLen / 2.0);

				cornerEntries[i] = points[i] - Vector2.Normalize(inVec) * (float)rIn;
				cornerExits[i] = points[i] + Vector2.Normalize(outVec) * (float)rOut;
			}
		}

		var pathVertices = new List<Vector2>();
		var pathSegmentLengths = new List<double>();
		var totalLength = 0.0;

		void AddSegment(Vector2 to)
		{
			var from = pathVertices[^1];
			var length = (to - from).Length();
			pathVertices.Add(to);
			pathSegmentLengths.Add(length);
			totalLength += length;
		}

		void SampleArc(Vector2 p0, Vector2 control, Vector2 p1)
		{
			var chord = (p1 - p0).Length();
			var sampleCount = Math.Max(3, (int)(chord / 512.0));

			for (var s = 1; s <= sampleCount; s++)
			{
				var t = s / (double)sampleCount;
				var oneMinusT = 1.0 - t;

				var a = (float)(oneMinusT * oneMinusT);
				var b = (float)(2.0 * oneMinusT * t);
				var c = (float)(t * t);

				var point = p0 * a + control * b + p1 * c;
				AddSegment(point);
			}
		}

		if (loopPath)
		{
			pathVertices.Add(cornerExits[0]!.Value);

			for (var i = 0; i < points.Length; i++)
			{
				var next = (i + 1) % points.Length;

				if (hasSmoothing && cornerEntries[next].HasValue && cornerExits[next].HasValue)
				{
					AddSegment(cornerEntries[next]!.Value);
					SampleArc(cornerEntries[next]!.Value, points[next], cornerExits[next]!.Value);
				}
				else
					AddSegment(points[next]);
			}
		}
		else
		{
			pathVertices.Add(points[0]);

			for (var i = 0; i < points.Length - 1; i++)
			{
				var next = i + 1;

				if (hasSmoothing && cornerEntries[next].HasValue && cornerExits[next].HasValue)
				{
					AddSegment(cornerEntries[next]!.Value);
					SampleArc(cornerEntries[next]!.Value, points[next], cornerExits[next]!.Value);
				}
				else
					AddSegment(points[next]);
			}
		}

		if (totalLength <= double.Epsilon)
			throw new LuaException("ViewportCamera.Move path has zero total length.");

		Vector2 GetPoint(double distance)
		{
			if (loopPath)
			{
				distance %= totalLength;
				if (distance < 0)
					distance += totalLength;
			}
			else if (distance >= totalLength)
				return pathVertices[^1];

			for (var i = 0; i < pathSegmentLengths.Count; i++)
			{
				var length = pathSegmentLengths[i];
				if (length <= double.Epsilon)
					continue;

				if (distance < length)
					return pathVertices[i] + (pathVertices[i + 1] - pathVertices[i]) * (float)(distance / length);

				distance -= length;
			}

			return loopPath ? pathVertices[0] : pathVertices[^1];
		}

		var position = pathVertices[0];
		var pathDistance = 0.0;
		var lastTime = Game.RunTime;

		Vector2? Provider()
		{
			var currentTime = Game.RunTime;
			var dt = currentTime - lastTime;
			lastTime = currentTime;

			const double MaxStep = 0.25;
			var step = Math.Min(dt / 1000.0, MaxStep);
			pathDistance += speedWorldUnits * step;

			if (!loopPath && pathDistance >= totalLength)
			{
				position = pathVertices[^1];
				viewport.ViewportCenterProvider = null;
				this.activeProvider = null;
				return position;
			}

			position = GetPoint(pathDistance);
			return position;
		}

		this.activeProvider = Provider;
		viewport.ViewportCenterProvider = Provider;
	}

	[Desc("Cancels an active camera path movement installed by this global. " +
		"If another system has taken over the viewport provider, this is a no-op.")]
	public void Cancel()
	{
		if (this.Context.WorldRenderer.Viewport.ViewportCenterProvider == this.activeProvider)
			this.Context.WorldRenderer.Viewport.ViewportCenterProvider = null;

		this.activeProvider = null;
	}
}
