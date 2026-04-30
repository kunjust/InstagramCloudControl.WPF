using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using InstagramCloudControl.WPF.Models;

namespace InstagramCloudControl.WPF.ViewModels;

/// <summary>
/// 模拟器列表状态 ViewModel。
/// </summary>
internal sealed partial class SimulatorListViewModel : ObservableObject
{
    private readonly DispatcherTimer _searchRefreshTimer;
    private bool _pendingSimulatorsViewRefresh;
    private bool _isUpdatingSimulators;

    [ObservableProperty]
    private ObservableCollection<SimulatorInfo> _simulators = new();

    [ObservableProperty]
    private int _onlineCount;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>
    /// 构造函数。
    /// </summary>
    public SimulatorListViewModel()
    {
        SimulatorsView = CollectionViewSource.GetDefaultView(Simulators);
        SimulatorsView.Filter = FilterSimulators;

        _searchRefreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _searchRefreshTimer.Tick += (s, e) =>
        {
            _searchRefreshTimer.Stop();
            TryRefreshSimulatorsView();
        };
    }

    /// <summary>
    /// 模拟器视图。
    /// </summary>
    public System.ComponentModel.ICollectionView SimulatorsView { get; }

    /// <summary>
    /// 应用最新的模拟器列表快照。
    /// </summary>
    /// <param name="simList">模拟器快照。</param>
    public void ApplySimulatorSnapshot(IReadOnlyList<(int index, string name, bool running)> simList)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => ApplySimulatorSnapshotInternal(simList));
            return;
        }

        ApplySimulatorSnapshotInternal(simList);
    }

    private void ApplySimulatorSnapshotInternal(IReadOnlyList<(int index, string name, bool running)> simList)
    {
        if (Simulators.Count != simList.Count || Simulators.Count == 0)
        {
            var selectedIndexes = new List<int>();
            foreach (var sim in Simulators)
            {
                if (sim.IsSelected)
                {
                    selectedIndexes.Add(sim.Index);
                }
            }

            try
            {
                _isUpdatingSimulators = true;
                Simulators.Clear();
                foreach (var (index, name, running) in simList)
                {
                    Simulators.Add(new SimulatorInfo
                    {
                        Index = index,
                        Name = name,
                        Status = running ? "运行中" : "已关闭",
                        IsOnline = running,
                        IsSelected = selectedIndexes.Contains(index)
                    });
                }
            }
            finally
            {
                _isUpdatingSimulators = false;
                if (_pendingSimulatorsViewRefresh)
                {
                    TryRefreshSimulatorsView();
                }
            }
        }
        else
        {
            for (int i = 0; i < simList.Count; i++)
            {
                var (index, name, running) = simList[i];
                var targetSim = i < Simulators.Count ? Simulators[i] : null;

                if (targetSim != null && targetSim.Index == index)
                {
                    UpdateSimulator(targetSim, name, running);
                }
                else
                {
                    foreach (var sim in Simulators)
                    {
                        if (sim.Index == index)
                        {
                            UpdateSimulator(sim, name, running);
                            break;
                        }
                    }
                }
            }
        }

        TotalCount = Simulators.Count;
        OnlineCount = Simulators.Count(s => s.IsOnline);
    }

    private bool FilterSimulators(object item)
    {
        if (item is not SimulatorInfo sim)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return sim.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
               sim.Index.ToString().Contains(SearchText);
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_isUpdatingSimulators)
        {
            _pendingSimulatorsViewRefresh = true;
            return;
        }

        _searchRefreshTimer.Stop();
        _searchRefreshTimer.Start();
    }

    private void TryRefreshSimulatorsView()
    {
        try
        {
            SimulatorsView.Refresh();
            _pendingSimulatorsViewRefresh = false;
        }
        catch (InvalidOperationException)
        {
            _pendingSimulatorsViewRefresh = true;
        }
    }

    private static void UpdateSimulator(SimulatorInfo sim, string name, bool running)
    {
        if (sim.IsOnline != running || sim.Name != name)
        {
            sim.IsOnline = running;
            sim.Status = running ? "运行中" : "已关闭";
            sim.Name = name;
        }
    }
}
