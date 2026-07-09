using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class Main
{
    private void ConfigureCampaignShell()
    {
        _campaignSaveStore = new CampaignSaveStore(ProjectSettings.GlobalizePath("user://campaign.json"));
        _newCampaignOverwriteDialog = new ConfirmationDialog
        {
            Title = "새 캠페인 시작",
            DialogText = "기존 campaign.json 세이브를 덮어쓰고 새 캠페인을 시작할까요?",
            OkButtonText = "덮어쓰기",
            CancelButtonText = "취소",
        };
        _newCampaignOverwriteDialog.Confirmed += BeginNewCampaignSelection;
        AddChild(_newCampaignOverwriteDialog);

        RefreshCampaignSaveState();
        _titleScreen.ContinueRequested += ContinueCampaign;
        _titleScreen.NewCampaignRequested += RequestNewCampaign;
        _titleScreen.FreeDayRequested += StartFreeDay;
        _titleScreen.QuitRequested += () => GetTree().Quit();

        _airportSelectScreen.SetCards(CampaignShellCatalog.CreateAirportCards(_campaignSave));
        _airportSelectScreen.AirportSelected += SelectCampaignAirport;
        _airportSelectScreen.BackRequested += ShowTitleScreen;

        _dayBriefingScreen.StartDayRequested += StartCampaignDay;
        _dayBriefingScreen.BackRequested += ShowAirportSelectScreen;
        _dayBriefingScreen.OfferAccepted += AcceptCampaignOffer;
        _dayBriefingScreen.OfferRejected += RejectCampaignOffer;
    }

    private void ShowTitleScreen()
    {
        ShowGameplayShell(false);
        RefreshCampaignSaveState();
        _titleScreen.Visible = true;
        _airportSelectScreen.Visible = false;
        _dayBriefingScreen.Visible = false;
        _titleScreen.MoveToFront();
    }

    private void ShowAirportSelectScreen()
    {
        ShowGameplayShell(false);
        _airportSelectScreen.SetCards(CampaignShellCatalog.CreateAirportCards(_campaignSave));
        _titleScreen.Visible = false;
        _airportSelectScreen.Visible = true;
        _dayBriefingScreen.Visible = false;
        _airportSelectScreen.MoveToFront();
    }

    private void ShowDayBriefingForAirport(string airportId)
    {
        var card = CampaignShellCatalog.CreateAirportCards(_campaignSave)
            .FirstOrDefault(item => string.Equals(item.AirportId, airportId, StringComparison.OrdinalIgnoreCase)) ??
            CampaignShellCatalog.GetAirportCard(airportId);
        if (card.IsLocked)
        {
            return;
        }

        _campaignAirportId = card.AirportId;
        _pendingCampaignScenarioPath = ResolveCampaignScenarioPath(card.AirportId);
        if (!File.Exists(_pendingCampaignScenarioPath))
        {
            PushUiToast($"캠페인 시나리오 없음: {card.ScenarioFileName}", isError: true);
            ShowAirportSelectScreen();
            return;
        }

        _campaignOffers = CampaignOfferGenerator.Generate(_campaignSave);
        _dayBriefingScreen.SetBriefing(BuildCampaignDayBriefing(card.AirportId, _pendingCampaignScenarioPath));
        _dayBriefingScreen.SetOffers(_campaignOffers);
        ShowGameplayShell(false);
        _titleScreen.Visible = false;
        _airportSelectScreen.Visible = false;
        _dayBriefingScreen.Visible = true;
        _dayBriefingScreen.MoveToFront();
    }

    private void StartFreeDay()
    {
        if (_defaultSessionOptions is null)
        {
            return;
        }

        StartGameplaySession(_defaultSessionOptions, campaignMode: false, toastMessage: null, applyStartupAutomation: false);
    }

    private void StartCampaignDay()
    {
        var scenarioPath = _pendingCampaignScenarioPath ?? ResolveCampaignScenarioPath(_campaignAirportId);
        if (!File.Exists(scenarioPath))
        {
            PushUiToast($"캠페인 시나리오 없음: {Path.GetFileName(scenarioPath)}", isError: true);
            ShowAirportSelectScreen();
            return;
        }

        var activeContracts = _campaignSave?.ActiveContracts ?? new List<CampaignContractSaveData>();
        var sessionScenarioPath = activeContracts.Count == 0
            ? scenarioPath
            : CampaignScenarioOverlayBuilder.WriteMergedScenario(
                scenarioPath,
                activeContracts,
                Path.Combine(_logsRoot, "campaign-overlays", $"{_campaignAirportId}-D{_campaignDayNumber:000}.json"));
        var options = CreateOptionsForScenario(sessionScenarioPath, _campaignSave?.NextDaySeed ?? CreateCampaignSeed(_campaignAirportId, _campaignDayNumber));
        var card = CampaignShellCatalog.GetAirportCard(_campaignAirportId);
        StartGameplaySession(options, campaignMode: true, toastMessage: $"{card.Name} D+{_campaignDayNumber} 운영 시작", applyStartupAutomation: false);
    }

    private void StartGameplaySession(
        GameSimulationSessionOptions options,
        bool campaignMode,
        string? toastMessage,
        bool applyStartupAutomation)
    {
        DisposeCurrentSession();
        ResetSessionUiState();
        _isCampaignMode = campaignMode;
        _session = new GameSimulationSession(options);
        TryInitializeTowerRuntime(_projectRoot, _session);
        SelectScenarioPathInSelector(options.ScenarioPath);
        ShowGameplayShell(true);
        ConsumeRecords(_session.DrainNewRecords());
        OnBoardScrollChanged(_boardScroll.ScrollHorizontal);
        RefreshViewsAndDetails();
        RefreshHud();
        SetView(!string.IsNullOrWhiteSpace(_captureTowerPath) && _towerLayout is not null ? ActiveView.Tower : ActiveView.Board);

        if (!string.IsNullOrWhiteSpace(toastMessage))
        {
            PushUiToast(toastMessage, isError: false);
        }

        if (applyStartupAutomation)
        {
            ApplyStartupAutomation();
        }
    }

    private void ResetSessionUiState()
    {
        _towerLayout = null;
        _towerTracker = null;
        _towerViewButton.Disabled = false;
        _selectedFlightNumber = null;
        _warningEventCount = 0;
        _warningCenter.Clear();
        _warningCenterPanel.Visible = false;
        _daySummaryShown = false;
        _daySummaryPanel.Visible = false;
        _activeDiversionRequestId = null;
        RemoveActiveDiversionToast();
        _campaignSummarySaved = false;
        foreach (var entry in _toastEntries.Values.ToArray())
        {
            RemoveToast(entry);
        }

        ClearDragState();
    }

    private void ShowGameplayShell(bool visible)
    {
        _hudMargin.Visible = visible;
        _fleetStatusLabel.Visible = visible;
        _versionLabel.Visible = visible;
        _diagnosticMetricsLabel.Visible = visible && _diagnosticsEnabled;
        _diagnosticLogLabel.Visible = visible && _diagnosticsEnabled;
        _warningCenterPanel.Visible = visible && _warningCenterPanel.Visible;
        _dragTooltipPanel.Visible = visible && _dragTooltipPanel.Visible;
        _titleScreen.Visible = !visible && _titleScreen.Visible;
        _airportSelectScreen.Visible = !visible && _airportSelectScreen.Visible;
        _dayBriefingScreen.Visible = !visible && _dayBriefingScreen.Visible;
    }

    private void ApplyStartupAutomation()
    {
        if (_session is null)
        {
            return;
        }

        if (_captureAdvanceMinutes > 0)
        {
            FastForwardForCapture(_captureAdvanceMinutes);
        }

        if (string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_START_PAUSED"), "1", StringComparison.OrdinalIgnoreCase))
        {
            _session.TogglePause();
        }

        ApplyCaptureChainLayerIfRequested();
        ApplyCaptureAirlineTagLayerIfRequested();
        ApplyCaptureBoardZoomIfRequested();
        ApplyCaptureContractSelectionIfRequested();
        ApplyCaptureDragPreviewIfRequested();
        ApplyCaptureRecoveryQueueDragPreviewIfRequested();
        ApplyCaptureDisclosureIfRequested();
        ApplyCaptureDetailColumnIfRequested();
        ApplyCaptureWarningCenterIfRequested();
        TryShowDaySummary();
        RunNextDayCyclesForCapture();

        if (!string.IsNullOrWhiteSpace(_captureBoardPath) || !string.IsNullOrWhiteSpace(_captureTowerPath))
        {
            CaptureViewSoon();
        }
    }

    private bool ShouldAutoStartGameplayForAutomation()
    {
        return !string.IsNullOrWhiteSpace(_captureBoardPath) ||
            !string.IsNullOrWhiteSpace(_captureTowerPath) ||
            _captureAdvanceMinutes > 0 ||
            _nextDayCycleCount > 0 ||
            !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DETAIL_WIDTH")) ||
            string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DETAIL_COLUMN_COLLAPSED"), "1", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DETAIL_COLLAPSED")) ||
            string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_RECOVERY_EXPANDED"), "1", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DRAG_FLIGHT")) ||
            !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_RECOVERY_DRAG")) ||
            string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_AIRLINE_TAG_LAYER"), "1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_WARNING_CENTER"), "1", StringComparison.OrdinalIgnoreCase);
    }

    private void ShowShellCaptureScreen()
    {
        var target = string.IsNullOrWhiteSpace(_captureShellScreen) ? "title" : _captureShellScreen.Trim().ToLowerInvariant();
        if (target == "airport")
        {
            ShowAirportSelectScreen();
            return;
        }

        if (target == "briefing")
        {
            ApplyCampaignCaptureStateIfRequested();
            ShowDayBriefingForAirport("GMP");
            return;
        }

        ShowTitleScreen();
    }

    private void ApplyCampaignCaptureStateIfRequested()
    {
        var dayText = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_CAMPAIGN_DAY");
        if (!int.TryParse(dayText, out var dayNumber))
        {
            return;
        }

        var seedText = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_CAMPAIGN_SEED");
        var seed = int.TryParse(seedText, out var parsedSeed) ? parsedSeed : CreateCampaignSeed("GMP", dayNumber);
        var save = CampaignSaveData.CreateNew("GMP", seed) with { DayNumber = Math.Max(1, dayNumber) };
        ApplyCampaignSave(save);
    }

    private bool ShouldStartCampaignContractCapture()
    {
        return !string.IsNullOrWhiteSpace(_captureBoardPath) &&
            string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_CAMPAIGN_CONTRACT"), "1", StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyCampaignContractCaptureState()
    {
        var dayText = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_CAMPAIGN_DAY");
        var dayNumber = int.TryParse(dayText, out var parsedDay) ? Math.Max(1, parsedDay) : 3;
        var seedText = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_CAMPAIGN_SEED");
        var seed = int.TryParse(seedText, out var parsedSeed) ? parsedSeed : CreateCampaignSeed("GMP", dayNumber);
        var save = CampaignSaveData.CreateNew("GMP", seed) with
        {
            DayNumber = dayNumber,
            ActiveContracts = new List<CampaignContractSaveData>
            {
                new("CON-CAPTURE-KE", "KE", "대한항공 캡처 계약")
                {
                    OfferId = "CAPTURE-KE",
                    RoundTripsPerDay = 2,
                    PreferredArrivalTime = "06:10",
                    DurationDays = 3,
                    RemainingDays = 3,
                    RevenueBonusPerDeparture = 600_000,
                },
            },
        };
        ApplyCampaignSave(save);
    }

    private void RefreshCampaignSaveState()
    {
        var load = _campaignSaveStore.Load();
        if (load.Status == CampaignSaveLoadStatus.Loaded)
        {
            ApplyCampaignSave(load.Save!);
            _titleScreen.SetState(hasSave: true, load.Save!.BuildTitleSummary(), _runtimeVersion);
            return;
        }

        _campaignSave = null;
        _campaignDayNumber = 1;
        _campaignAirportId = "GMP";
        _campaignReputationSummary = "평판 B+";

        if (load.Status == CampaignSaveLoadStatus.Corrupt)
        {
            WriteCampaignSaveError(load);
            _titleScreen.SetState(
                hasSave: false,
                "campaign.json 손상: 이어하기를 비활성화했습니다. 새 캠페인으로 복구하세요.",
                _runtimeVersion,
                showFreeDay: false);
            return;
        }

        _titleScreen.SetState(hasSave: false, saveSummary: null, _runtimeVersion);
    }

    private void ContinueCampaign()
    {
        var load = _campaignSaveStore.Load();
        if (load.Status != CampaignSaveLoadStatus.Loaded)
        {
            RefreshCampaignSaveState();
            return;
        }

        _creatingNewCampaign = false;
        ApplyCampaignSave(load.Save!);
        ShowDayBriefingForAirport(_campaignAirportId);
    }

    private void RequestNewCampaign()
    {
        if (_campaignSaveStore.Load().Status == CampaignSaveLoadStatus.Loaded)
        {
            _newCampaignOverwriteDialog.PopupCentered();
            return;
        }

        BeginNewCampaignSelection();
    }

    private void BeginNewCampaignSelection()
    {
        _creatingNewCampaign = true;
        ShowAirportSelectScreen();
    }

    private void SelectCampaignAirport(string airportId)
    {
        if (_creatingNewCampaign)
        {
            CreateNewCampaign(airportId);
            return;
        }

        ShowDayBriefingForAirport(airportId);
    }

    private void CreateNewCampaign(string airportId)
    {
        var card = CampaignShellCatalog.CreateAirportCards(_campaignSave)
            .FirstOrDefault(item => string.Equals(item.AirportId, airportId, StringComparison.OrdinalIgnoreCase)) ??
            CampaignShellCatalog.GetAirportCard(airportId);
        if (card.IsLocked)
        {
            return;
        }

        var save = CampaignSaveData.CreateNew(card.AirportId, CreateCampaignSeed(card.AirportId, 1));
        _campaignSaveStore.Save(save);
        ApplyCampaignSave(save);
        _creatingNewCampaign = false;
        ShowDayBriefingForAirport(card.AirportId);
    }

    private void ApplyCampaignSave(CampaignSaveData save)
    {
        _campaignSave = save;
        _campaignAirportId = save.AirportId;
        _campaignDayNumber = Math.Max(1, save.DayNumber);
        _campaignReputationSummary = save.BuildReputationSummary();
    }

    private void PersistCampaignDaySummary(DaySummary summary)
    {
        if (!_isCampaignMode || _campaignSummarySaved)
        {
            return;
        }

        var currentSave = _campaignSave ?? CampaignSaveData.CreateNew(_campaignAirportId, CreateCampaignSeed(_campaignAirportId, _campaignDayNumber));
        var nextSeed = CreateCampaignSeed(_campaignAirportId, Math.Max(1, _campaignDayNumber) + 1);
        var nextSave = currentSave.AdvanceToNextDay(summary, nextSeed);
        _campaignSaveStore.Save(nextSave);
        ApplyCampaignSave(nextSave);
        _campaignSummarySaved = true;
    }

    private void AcceptCampaignOffer(string offerId, int timeOffsetMinutes)
    {
        var offer = _campaignOffers.FirstOrDefault(item => string.Equals(item.OfferId, offerId, StringComparison.OrdinalIgnoreCase));
        if (offer is null)
        {
            return;
        }

        var currentSave = _campaignSave ?? CampaignSaveData.CreateNew(_campaignAirportId, CreateCampaignSeed(_campaignAirportId, _campaignDayNumber));
        if (currentSave.ActiveContracts.Any(contract => string.Equals(contract.OfferId, offerId, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var contracts = currentSave.ActiveContracts.ToList();
        contracts.Add(offer.Accept(timeOffsetMinutes));
        var nextSave = currentSave with { ActiveContracts = contracts };
        _campaignSaveStore.Save(nextSave);
        ApplyCampaignSave(nextSave);
        _campaignOffers = _campaignOffers.Where(item => !string.Equals(item.OfferId, offerId, StringComparison.OrdinalIgnoreCase)).ToArray();
        _dayBriefingScreen.SetOffers(_campaignOffers);
        PushUiToast($"{offer.AirlineName} 오퍼 수락: {FormatOfferOffset(timeOffsetMinutes)}", isError: false);
    }

    private void RejectCampaignOffer(string offerId)
    {
        _campaignOffers = _campaignOffers.Where(item => !string.Equals(item.OfferId, offerId, StringComparison.OrdinalIgnoreCase)).ToArray();
        _dayBriefingScreen.SetOffers(_campaignOffers);
    }

    private static string FormatOfferOffset(int minutes)
    {
        return minutes switch
        {
            < 0 => $"{Math.Abs(minutes)}분 앞당김",
            > 0 => $"{minutes}분 늦춤",
            _ => "희망 시간 유지",
        };
    }

    private void WriteCampaignSaveError(CampaignSaveLoadResult load)
    {
        try
        {
            Directory.CreateDirectory(_logsRoot);
            File.AppendAllText(
                Path.Combine(_logsRoot, "crash.txt"),
                $"[{DateTime.UtcNow:O}] campaign save parse failed: {load.ErrorMessage} ({load.SavePath}){System.Environment.NewLine}");
        }
        catch (Exception exception)
        {
            GD.PrintErr($"campaign save error logging failed: {exception.Message}");
        }
    }

    private void SelectScenarioPathInSelector(string scenarioPath)
    {
        foreach (var entry in _scenarioPathsByItem)
        {
            if (string.Equals(Path.GetFullPath(entry.Value), Path.GetFullPath(scenarioPath), StringComparison.OrdinalIgnoreCase))
            {
                _scenarioSelect.Select(entry.Key);
                return;
            }
        }
    }

    private string ResolveCampaignScenarioPath(string airportId)
    {
        var fileName = CampaignShellCatalog.GetAirportCard(airportId).ScenarioFileName;
        return Path.Combine(_projectRoot, "data", "scenarios", fileName);
    }

    private CampaignDayBriefing BuildCampaignDayBriefing(string airportId, string scenarioPath)
    {
        var scenario = ReplayScenarioLoader.Load(scenarioPath);
        var peaks = BuildPeakWindows(scenario);
        var forecasts = BuildSpecialForecasts(scenario);
        return CampaignShellCatalog.BuildDayBriefing(
            airportId,
            _campaignDayNumber,
            _campaignReputationSummary,
            scenario.Rotations.Count,
            scenario.Rotations.Count(rotation => rotation.DepartureSlotTime.HasValue),
            peaks,
            forecasts);
    }

    private static IEnumerable<CampaignPeakWindow> BuildPeakWindows(AirportScenario scenario)
    {
        var countsByHour = new Dictionary<TimeSpan, int>();
        foreach (var rotation in scenario.Rotations)
        {
            AddOperation(rotation.ArrivalSlotTime);
            if (rotation.DepartureSlotTime.HasValue)
            {
                AddOperation(rotation.DepartureSlotTime.Value);
            }
        }

        return countsByHour
            .Select(item => new CampaignPeakWindow(item.Key, item.Key + TimeSpan.FromHours(1), item.Value))
            .OrderByDescending(item => item.OperationCount)
            .ThenBy(item => item.StartTime)
            .Take(2)
            .ToArray();

        void AddOperation(TimeSpan time)
        {
            var hour = TimeSpan.FromHours(Math.Floor(time.TotalHours));
            countsByHour[hour] = countsByHour.GetValueOrDefault(hour) + 1;
        }
    }

    private static IEnumerable<string> BuildSpecialForecasts(AirportScenario scenario)
    {
        var forecasts = new List<(TimeSpan StartTime, string Text)>();
        forecasts.AddRange(scenario.RunwayClosures.Select(item => (
            item.StartTime,
            $"{item.StartTime:hh\\:mm}-{item.EndTime:hh\\:mm} 활주로 폐쇄 위험 ({item.Reason})")));
        forecasts.AddRange(scenario.RunwayCapacityProfiles.Select(item => (
            item.StartTime,
            $"{item.StartTime:hh\\:mm}-{item.EndTime:hh\\:mm} 활주로 용량 {item.CapacityPerHour}/h ({item.Reason})")));
        forecasts.AddRange(scenario.GroundStops.Select(item => (
            item.StartTime,
            $"{item.StartTime:hh\\:mm}-{item.EndTime:hh\\:mm} {item.Origin} 그라운드 스톱 +{item.DelayMinutes}분 ({item.Reason})")));

        return forecasts
            .OrderBy(item => item.StartTime)
            .Select(item => item.Text)
            .Take(1)
            .ToArray();
    }

    private static int CreateCampaignSeed(string airportId, int dayNumber)
    {
        unchecked
        {
            var hash = 20260705;
            foreach (var ch in airportId.ToUpperInvariant())
            {
                hash = (hash * 31) + ch;
            }

            return hash ^ (Math.Max(1, dayNumber) * 1009);
        }
    }
}
