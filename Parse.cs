using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using AutoServer.Common;
using WeiGuiJiLuQuChong.Model.FCDB_HF;
using WeiGuiJiLuQuChong.Model.ReportDB;
using WeiGuiJiLuQuChong.Model.RReportTask;
using System.Reflection;
using Parse.Common;
using System.Text.RegularExpressions;
using finchinahf.form.data;

namespace WeiGuiJiLuQuChong
{
    /// <summary>
    /// 违规记录去重
    /// </summary>
    public class Parse : ParseBase
    {
        private string connStr, midConnStr, bConnStr205, bConnStr206;
        private DAL dal = new DAL();
        private string sqlTask, beginTMStamp;
        private int taskID;
        private iLog log;
        
        public override void Run(Dictionary<string, string> dict, iLog log)
        {
            this.log = log;
            try
            {
                if (!GetConfig(dict))
                {
                    return;
                }
                
                EWork_TaskUpon eWorkTaskUpon = dal.GetDataList<EWork_TaskUpon>($"select * from eWork_TaskUpon with(nolock) where TaskID = {taskID}", connStr).FirstOrDefault();
                if (eWorkTaskUpon != null)
                    beginTMStamp = eWorkTaskUpon.BussType;
                else 
                {
                    EWork_TaskUpon eWorkTaskUponModel = new EWork_TaskUpon
                    {
                        TaskID = taskID,
                        BussType = beginTMStamp 
                    };
                    DBHelp.BulkInsert(new List<EWork_TaskUpon> { eWorkTaskUponModel }, connStr);
                }
                sqlTask = sqlTask.Replace("###", beginTMStamp);
                //sqlTask = "select * from FCDB_HF..CgRec order by TMStamp";
                List<CgRec> cgRecs = dal.GetDataList<CgRec>(sqlTask, bConnStr205);
                if (cgRecs.Count > 0)
                {
                    string bussType = "0x" + BitConverter.ToString(cgRecs.Last().TMStamp).Replace("-", "");
                    SqlModel.ExecutePro($"update eWork_TaskUpon set BussType = '{bussType}' where TaskID = {taskID}", connStr);
                    foreach (CgRec cgRec in cgRecs)
                    {
                        try
                        {
                            log.Info("当前解析ID:{0}", cgRec.CgRecID);
                            int? eventCode = dal.GetDataList<int?>($"select EventCode from CgRec_VE with(nolock) where CgRecID = {cgRec.CgRecID}", bConnStr205).FirstOrDefault();
                            if (eventCode == null) // 事件内码有时入的比较晚，这种情况，刷新此条数据的时间戳，等待下次比对
                            {
                                SqlModel.ExecutePro($"update CgRec set CompanyCode = '{cgRec.CompanyCode}' where CgRecID = {cgRec.CgRecID}", bConnStr205);
                                continue;
                            }
                            ParseData(cgRec, eventCode);
                        }
                        catch (Exception e)
                        {
                            log.Error("ID:{0} 解析失败：{1}", cgRec.CgRecID, e.ToString());
                        }
                    }
                }
            }
            catch (Exception e)
            {
                log.Error(e.ToString());
            }
        }
        private bool GetConfig(Dictionary<string, string> dict)
        {
            string msg = string.Empty;
            string errMsg = string.Empty;
            string server = dict.ContainsKey("下载库") ? dict["下载库"] : string.Empty;
            connStr = ConnectionStringUtil.Get(server, "RReportTask", out errMsg);
            msg += errMsg;
            midConnStr = ConnectionStringUtil.Get(server, "ReportDB", out errMsg);
            msg += errMsg;
            server = dict.ContainsKey("业务库205") ? dict["业务库205"] : string.Empty;
            bConnStr205 = ConnectionStringUtil.Get(server, "FCDB_HF", out errMsg);
            msg += errMsg;
            server = dict.ContainsKey("业务库206") ? dict["业务库206"] : string.Empty;
            bConnStr206 = ConnectionStringUtil.Get(server, "FCDB_GFDB", out errMsg);
            msg += errMsg;
            sqlTask = dict["sqlTask"];
            beginTMStamp = dict["beginTMStamp"];
            taskID = int.Parse(dict["taskID"]);
            if (string.IsNullOrEmpty(msg))
            {
                return true;
            }
            else
            {
                log.Error(msg);
                return false;
            }
        }

        private void ParseData(CgRec cgRec, int? eventCode)
        {
            // 去重思路：依次读取 CgRec 表中的数据，与数据库中已存在的数据进行对比，如果已存在则删除
            string sql = $"select * from CgRecParty with(nolock) where CgRecID = {cgRec.CgRecID}";
            List<CgRecParty> cgRecParties = dal.GetDataList<CgRecParty>(sql, bConnStr205);
            List<Record> records = DetectDuplication(cgRec, cgRecParties, false); // 本条数据对应的重复记录，前向查找（isBackwardSearching = false）
            records.Sort((x, y) => x.CgRec.CgRecID.CompareTo(y.CgRec.CgRecID));   // 按 cgRecID 原地排序

            // 判断记录表的数据是否需要去重
            List<Record> midBackwardSearchingRecords = new List<Record>(); // 一个 cgRecID 对应多个当事人数据在中间的后向查找重复记录
            List<Record> backwardSearchingRecords = new List<Record>();    // 一个 cgRecID 对应多个当事人数据在最前面的后向查找重复记录
            if (records.Count > 0)
            {
                // 存在情况：
                // cgRecID: 1 cgRecParty3: 张三                    cgRecID: 1 cgRecParty3: 张三
                // cgRecID: 2 cgRecParty3：李四         或者       cgRecID: 2 cgRecParty3: 张三、李四
                // cgRecID: 3 cgRecParty3: 张三、李四              cgRecID: 3 cgRecParty3: 李四
                // 此时需将一个 cgRecID 对应一个当事人的数据合并起来进行比较
                List<CgRecParty> sumCmpCgRecParties = new List<CgRecParty>();
                if (cgRecParties.Count > 1)
                {
                    List<string> partyCodes = records.SelectMany(x => x.CgRecParties).Select(y => y.CgRecParty2).ToList();
                    if (partyCodes.Count == cgRecParties.Count && partyCodes.Distinct().Count() == cgRecParties.Count)
                        records.ForEach(x => sumCmpCgRecParties.AddRange(x.CgRecParties));
                    else
                    {
                        midBackwardSearchingRecords = DetectDuplication(cgRec, cgRecParties, true);
                        partyCodes.AddRange(midBackwardSearchingRecords.SelectMany(x => x.CgRecParties).Select(y => y.CgRecParty2).ToList());
                        if (partyCodes.Count == cgRecParties.Count && partyCodes.Distinct().Count() == cgRecParties.Count)
                        {
                            midBackwardSearchingRecords.Sort((x, y) => x.CgRec.CgRecID.CompareTo(y.CgRec.CgRecID));
                            records.ForEach(x => sumCmpCgRecParties.AddRange(x.CgRecParties));
                            midBackwardSearchingRecords.ForEach(x => sumCmpCgRecParties.AddRange(x.CgRecParties));
                        }
                    }
                }

                // 下述逻辑处理的为，先入库了一个 cgRecID，此 cgRecID 披露了多个当事人，后每个当事人分别对应入了一个 cgRecID
                // 即入库顺序：
                // cgRecID: 1 cgRecParty3: 张三、李四
                // cgRecID: 2 cgRecParty3: 张三
                // cgRecID: 3 cgRecParty3：李四
                // 此时依次处理到 cgRecID 为 2、3 的数据时，需要根据 cgRecID 为 1 的数据（records 中唯一的数据），找全 cgRecID 为 2、3 的数据（BackwardSearchingRecords 中的数据），进行比较
                if (records.Count == 1 && records[0].CgRecParties.Count > 1)
                {
                    backwardSearchingRecords = DetectDuplication(records[0].CgRec, records[0].CgRecParties, true);
                    List<string> partyCodes = backwardSearchingRecords.SelectMany(x => x.CgRecParties).Select(y => y.CgRecParty2).ToList();
                    if (partyCodes.Count == records[0].CgRecParties.Count && partyCodes.Distinct().Count() == records[0].CgRecParties.Count)
                    {
                        backwardSearchingRecords.Sort((x, y) => x.CgRec.CgRecID.CompareTo(y.CgRec.CgRecID));
                        backwardSearchingRecords.Where(x => x.CgRec.CgRecID != cgRec.CgRecID).ToList().ForEach(x => cgRecParties.AddRange(x.CgRecParties));
                    }
                }

                List<CgRecParty> cmpCgRecParties = sumCmpCgRecParties;
                foreach (Record record in records)
                {
                    if (sumCmpCgRecParties.Count == 0) cmpCgRecParties = record.CgRecParties;
                    record.IsRemoved = IsRemoved(cgRec, cgRecParties, record.CgRec, cmpCgRecParties);
                }
            }

            // 入库与更新
            Mid_CgRecEvent_DupRmv midModel = new Mid_CgRecEvent_DupRmv // 中间表，记录去重情况，去重ID_DuplicateID、去重规则_DuplicateRule、数据状态_State
            {
                SourceTable = "1",
                IsDuprmv = 0,
                State = 1, // 1-首次入库，2-更新
                SourceID = cgRec.CgRecID,
                SourceGuid = cgRec.Guid,
                EventCode = eventCode
            };
            CgRecEvent_DupRmv dupModel = ModelClone<Mid_CgRecEvent_DupRmv, CgRecEvent_DupRmv>(midModel);
            dupModel.EvendCode = eventCode;
            if (records.Count > 0)
            {
                foreach (Record record in records)
                {
                    if (record.IsRemoved == false)
                    {
                        midModel.IsDuprmv = 1;
                        dupModel.IsDuprmv = 1;
                        midModel.DuplicateID += (string.IsNullOrEmpty(midModel.DuplicateID) ? "" : "、") + record.CgRec.CgRecID;
                        midModel.DuplicateRule += (string.IsNullOrEmpty(midModel.DuplicateRule) ? "" : "、") + record.DuplicateRule;
                    }
                    else
                    {
                        string duplicateID = "";
                        string duplicateRule = "";
                        if (backwardSearchingRecords.Count > 0) // 需要后向查找的情况
                        {
                            backwardSearchingRecords.ForEach(x => duplicateID += (string.IsNullOrEmpty(duplicateID) ? "" : "、") + x.CgRec.CgRecID);
                            backwardSearchingRecords.ForEach(x => duplicateRule += (string.IsNullOrEmpty(duplicateRule) ? "" : "、") + x.DuplicateRule);
                        }
                        else
                        {
                            duplicateID = cgRec.CgRecID.ToString();
                            duplicateRule = record.DuplicateRule;
                        }
                        SqlModel.ExecutePro($"update Mid_CgRecEvent_DupRmv set IsDupRmv = 1, DuplicateID = '{duplicateID}', DuplicateRule = '{duplicateRule}', " +
                            $"State = 2, EntryDate = '{DateTime.Today}', EntryTime = '{DateTime.Now:HH:mm:ss}' " +
                            $"where SourceTable = '1' and SourceID = {record.CgRec.CgRecID}", midConnStr); // 更新中间表
                        SqlModel.ExecutePro($"update CgRecEvent_DupRmv set IsDupRmv = 1, EntryDate = '{DateTime.Today}', EntryTime = '{DateTime.Now:HH:mm:ss}' " +
                            $"where SourceTable = '1' and SourceID = {record.CgRec.CgRecID} and isnull(Memo, '') = ''", bConnStr206); // 更新业务表
                    }
                }
                if (midModel.IsDuprmv == 1 && midBackwardSearchingRecords.Count > 0)
                {
                    midBackwardSearchingRecords.ForEach(x => midModel.DuplicateID += (string.IsNullOrEmpty(midModel.DuplicateID) ? "" : "、") + x.CgRec.CgRecID);
                    midBackwardSearchingRecords.ForEach(x => midModel.DuplicateRule += (string.IsNullOrEmpty(midModel.DuplicateRule) ? "" : "、") + x.DuplicateRule);
                }
            }

            if (dal.GetDataList<int>($"select count(*) from Mid_CgRecEvent_DupRmv where SourceTable = '1' and SourceID = {midModel.SourceID}", midConnStr).FirstOrDefault() == 0)
                DBHelp.BulkInsert(new List<Mid_CgRecEvent_DupRmv> { midModel }, midConnStr);
            else
            {
                SqlModel.ExecutePro($"update Mid_CgRecEvent_DupRmv set IsDupRmv = {midModel.IsDuprmv}, DuplicateID = {(midModel.DuplicateID == null ? "null" : $"'{midModel.DuplicateID}'")}, " +
                    $"DuplicateRule = {(midModel.DuplicateRule == null ? "null" : $"'{midModel.DuplicateRule}'")}, EntryDate = '{DateTime.Today}', EntryTime = '{DateTime.Now:HH:mm:ss}' " +
                    $"where SourceTable = '1' and SourceID = {midModel.SourceID}", midConnStr);
            }
            if (dal.GetDataList<int>($"select count(*) from CgRecEvent_duprmv where SourceTable = '1' and SourceID = {dupModel.SourceID}", bConnStr206).FirstOrDefault() == 0)
                DBHelp.BulkInsert(new List<CgRecEvent_DupRmv> { dupModel }, bConnStr206);
            else
            {
                SqlModel.ExecutePro($"update CgRecEvent_DupRmv set IsDupRmv = {dupModel.IsDuprmv}, EntryDate = '{DateTime.Today}', EntryTime = '{DateTime.Now:HH:mm:ss}' " +
                    $"where SourceTable = '1' and SourceID = {dupModel.SourceID} and isnull(Memo, '') = ''", bConnStr206);
            }
        }

        private string GetSqlCondition(string columnName, object value)
        {
            return value == null ? $"{columnName} is null" : $"{columnName} = {value}";
        }

        // ------查重------
        private List<Record> DetectDuplication(CgRec cgRec, List<CgRecParty> cgRecParties, bool isBackwardSearching)
        {
            List<Record> records = new List<Record>();
            if (cgRecParties.Exists(item => item.CgRecParty2 == "30472416" || item.CgRecParty2 == "80417026")) // 30472416、80417026 为第三方代码，表示不明确的当事人，如：股东、董事、高级管理人员等
                return records;                                                                                // 不明确的当事人，无法判断是不是同一个，默认为不同。此时，两条数据的当事人信息不存在包含关系，不再比对
            foreach (CgRecParty cgRecParty in cgRecParties)
            {
                // 查找疑似重复数据的 CgRecID
                string tmStamp = "0x" + BitConverter.ToString(cgRec.TMStamp).Replace("-", "");
                string sql = $"select a.CgRecID from CgRec a with(nolock) inner join CgRecParty b with(nolock) on a.CgRecID = b.CgRecID " +
                    $"where a.TMStamp {(isBackwardSearching ? ">" : "<")} {tmStamp} and {GetSqlCondition("a.CgRec13", cgRec.CgRec13)} " +
                    $"and b.CgRecParty2 = '{cgRecParty.CgRecParty2}' and b.CgRecParty5 = '{cgRecParty.CgRecParty5}' " +
                    $"and {GetSqlCondition("b.CgRecParty7", cgRecParty.CgRecParty7)} and {GetSqlCondition("b.CgRecParty9", cgRecParty.CgRecParty9)}";
                List<int> cgRecIDs = dal.GetDataList<int>(sql, bConnStr205);
                foreach (int cgRecID in cgRecIDs)
                {
                    sql = $"select IsDupRmv from CgRecEvent_duprmv with(nolock) where SourceTable = 1 and SourceID = {cgRecID} and IsDel = 0";
                    List<int> isDupRmvs = dal.GetDataList<int>(sql, bConnStr206);
                    if ((isBackwardSearching || isDupRmvs.Exists(item => item == 0)) && !records.Exists(item => item.CgRec.CgRecID == cgRecID)) // 该数据未被去重且未添加至记录表时，执行后面的判断
                        Judge(cgRec, cgRecParties, cgRecID, records);                                                                           // 后向时不管该条记录是否被去重
                }
            }
            return records;
        }

        private void Judge(CgRec cgRec, List<CgRecParty> cgRecParties, int cgRecID, List<Record> records)
        {
            string sql = $"select * from CgRec with(nolock) where CgRecID = {cgRecID}";
            CgRec cmpCgRec = dal.GetDataList<CgRec>(sql, bConnStr205).FirstOrDefault();
            sql = $"select * from CgRecParty with(nolock) where CgRecID = {cgRecID}";
            List<CgRecParty> cmpCgRecParties = dal.GetDataList<CgRecParty>(sql, bConnStr205);

            // 发文单位相同且当事人信息存在包含关系时才去判断是否真的重复
            if (cgRec.EqualsByIssuingAuthority(cmpCgRec) && (cgRecParties.All(x => cmpCgRecParties.Exists(y => y.EqualsByPartyInfo(x))) || cmpCgRecParties.All(y => cgRecParties.Exists(x => x.EqualsByPartyInfo(y)))))
            {
                // 从文件批号、日期两个角度判断
                if (!string.IsNullOrWhiteSpace(cgRec.CgRec9) && !string.IsNullOrWhiteSpace(cmpCgRec.CgRec9))
                {
                    cgRec.CgRec9 = Regex.Replace(cgRec.CgRec9, @"\s|^[^\d]*?(?=\[)", "");
                    cmpCgRec.CgRec9 = Regex.Replace(cmpCgRec.CgRec9, @"\s|^[^\d]*?(?=\[)", "");
                    if (Regex.Match(cgRec.CgRec9, @"^.*?(?=(\d+([号、，]|$)|(?<![\d－-])\d+[至－-]\d+(?![\d－-])|$))").Value == Regex.Match(cmpCgRec.CgRec9, @"^.*?(?=(\d+([号、，]|$)|(?<![\d－-])\d+[至－-]\d+(?![\d－-])|$))").Value)
                    {
                        HashSet<long> batchNumbers = new HashSet<long>(Regex.Matches(cgRec.CgRec9, @"\d+(?=([号、，]|$))").Cast<Match>().Select(m => long.Parse(m.Value)).ToList());
                        Match nosToNosMatch = Regex.Match(cgRec.CgRec9, @"(\d{1,8})[至－-](\d{1,8})");
                        if (nosToNosMatch.Success)
                        {
                            int m = int.Parse(nosToNosMatch.Groups[1].Value), n = int.Parse(nosToNosMatch.Groups[2].Value);
                            if (m < n)
                                batchNumbers.UnionWith(Enumerable.Range(m, n - m + 1).Select(x => (long)x).ToList());
                        }
                        HashSet<long> cmpBatchNumbers = new HashSet<long>(Regex.Matches(cmpCgRec.CgRec9, @"\d+(?=([号、，]|$))").Cast<Match>().Select(m => long.Parse(m.Value)).ToList());
                        Match cmpNosToNosMatch = Regex.Match(cmpCgRec.CgRec9, @"(\d{1,8})[至－-](\d{1,8})");
                        if (cmpNosToNosMatch.Success)
                        {
                            int m = int.Parse(cmpNosToNosMatch.Groups[1].Value), n = int.Parse(cmpNosToNosMatch.Groups[2].Value);
                            if (m < n)
                                cmpBatchNumbers.UnionWith(Enumerable.Range(m, n - m + 1).Select(x => (long)x).ToList());
                        }
                        if ((batchNumbers.IsSubsetOf(cmpBatchNumbers) || cmpBatchNumbers.IsSubsetOf(batchNumbers)))
                        {
                            records.Add(new Record(cmpCgRec, cmpCgRecParties, "文件批号角度重复"));
                        }
                    }
                }
                else
                {
                    if ((cgRec.CgRec14 != null && cmpCgRec.CgRec14 != null && Math.Abs((cgRec.CgRec14.Value - cmpCgRec.CgRec14.Value).TotalDays) <= 3) ||
                        (cgRec.PublishDate != null && cmpCgRec.PublishDate != null && Math.Abs((cgRec.PublishDate.Value - cmpCgRec.PublishDate.Value).TotalDays) <= 3) ||
                        (cgRec.CgRec14 != null && cmpCgRec.PublishDate != null && Math.Abs((cgRec.CgRec14.Value - cmpCgRec.PublishDate.Value).TotalDays) <= 3) ||
                        (cgRec.PublishDate != null && cmpCgRec.CgRec14 != null && Math.Abs((cgRec.PublishDate.Value - cmpCgRec.CgRec14.Value).TotalDays) <= 3))
                    {
                        records.Add(new Record(cmpCgRec, cmpCgRecParties, "日期角度重复"));
                    }
                }
            }
        }

        private bool IsRemoved(CgRec cgRec, List<CgRecParty> cgRecParties, CgRec cmpCgRec, List<CgRecParty> cmpCgRecParties)
        {
            // 按以下顺序判断比对数据是否需要去重：当事人数量、来源权威性、入库优先级
            if (cmpCgRecParties.Count() < cgRecParties.Count())
                return true;
            if (cmpCgRecParties.Count() == cgRecParties.Count())
            {
                if (cmpCgRec.CgRec7 != "中国证券监督管理委员会" && cgRec.CgRec7 == "中国证券监督管理委员会")
                    return true;
                if (cmpCgRec.CgRecID > cgRec.CgRecID)
                    return true;
            }
            return false;
        }

        public TOut ModelClone<TIn, TOut>(TIn tIn)
        {
            TOut tOut = Activator.CreateInstance<TOut>();
            Type tInType = tIn.GetType();
            foreach (PropertyInfo itemOut in tOut.GetType().GetProperties())
            {
                BindingFlags bindingFlags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
                PropertyInfo itemIn = tInType.GetProperty(itemOut.Name, bindingFlags);
                if (itemIn != null)
                    itemOut.SetValue(tOut, itemIn.GetValue(tIn));
            }
            return tOut;
        }
    }
}
