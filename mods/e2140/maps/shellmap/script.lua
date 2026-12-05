CameraMovementPath = { camera1.Location, camera2.Location, camera3.Location }

SetupUnits = function()
	Trigger.AfterDelay(1, function()
		Utils.Do(Map.NamedActors, function(a)
			if a.HasProperty("TransportCrates") then
				a.TransportCrates()
			end
		end)
	end)
end

WorldLoaded = function()
	ED = Player.GetPlayer("ED")
	UCS = Player.GetPlayer("UCS")
	Trigger.AfterDelay(DateTime.Seconds(0.5), function()
		ED.GrantCondition("enable-ed-ai")
		UCS.GrantCondition("enable-ucs-ai")
	end)

	ViewportCamera.Move(CameraMovementPath, 1.5, 16, true)
end
