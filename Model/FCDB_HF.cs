using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Text.RegularExpressions;

namespace WeiGuiJiLuQuChong.Model.FCDB_HF
{
    public class FCDB_HFEntities : DbContext
    {
        public FCDB_HFEntities(string conn)
            : base(conn)
        {
            System.Data.Entity.Database.SetInitializer<FCDB_HFEntities>(null);
            ((IObjectContextAdapter)this).ObjectContext.CommandTimeout = 180;
        }

        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            modelBuilder.Conventions.Remove<System.Data.Entity.ModelConfiguration.Conventions.PluralizingTableNameConvention>();
        }

        public DbSet<CgRecEvent_DupRmv> CgRecEvent_DupRmv { get; set; }        
    }

    public partial class CgRec
    {
        public int CgRecID { get; set; }
        public string CompanyCode { get; set; }
        public Nullable<System.DateTime> PublishDate { get; set; }
        public string CgRec1 { get; set; }
        public string CgRec2 { get; set; }
        public string CgRec3 { get; set; } // 发文单位
        public string CgRec4 { get; set; }
        public string CgRec5 { get; set; }
        public string CgRec6 { get; set; }
        public string CgRec7 { get; set; } // 资料来源
        public string CgRec8 { get; set; }
        public string CgRec9 { get; set; } // 文件批号
        public string CgRec10 { get; set; }
        public Nullable<int> CgRec11 { get; set; }
        public Nullable<int> CgRec12 { get; set; }
        public Nullable<int> CgRec13 { get; set; } // 处罚实施状态
        public Nullable<System.DateTime> CgRec14 { get; set; } // 处罚日期
        public string Guid { get; set; }
        public string CgRec15 { get; set; }
        public string CgRec16 { get; set; }
        public Nullable<System.DateTime> CgRec17 { get; set; }
        public byte[] TMStamp { get; set; }

        public bool EqualsByIssuingAuthority(CgRec other)
        {
            bool isEqual = false;

            if (CgRec10 != null && other.CgRec10 != null &&
                Regex.IsMatch(CgRec10, "证券交易所|股份转让系统") && Regex.IsMatch(other.CgRec10, "证券交易所|股份转让系统")) // 交易所类型的用 标准发文单位_CgRec10 判断
            {
                HashSet<string> thisSet = new HashSet<string>(CgRec10.Split(','));
                HashSet<string> otherSet = new HashSet<string>(other.CgRec10.Split(','));
                isEqual = thisSet.SetEquals(otherSet);
            }
            else
            {
                if (CgRec3 == null && other.CgRec3 == null)
                {
                    isEqual = true;
                }
                else if (CgRec3 != null && other.CgRec3 != null)
                {
                    if ((CgRec3.Contains("证监会") && other.CgRec3.Contains("证监局")) ||
                        (other.CgRec3.Contains("证监会") && CgRec3.Contains("证监局")))
                    {
                        isEqual = true;
                    }
                    else
                    {
                        List<string> issuingAuthorities = Regex.Split(CgRec3, @"、|，|,").ToList();
                        List<string> cmpIssuingAuthorities = Regex.Split(other.CgRec3, @"、|，|,").ToList();
                        if (issuingAuthorities.All(x => cmpIssuingAuthorities.Exists(y => y.Contains(x))) || cmpIssuingAuthorities.All(y => issuingAuthorities.Exists(x => x.Contains(y))))
                        {
                            isEqual = true;
                        }
                    }
                }
            }

            return isEqual;
        }
    }

    public partial class CgRecParty
    {
        public int ID { get; set; }
        public int CgRecID { get; set; }
        public int CgRecParty1 { get; set; }
        public string CgRecParty2 { get; set; } // 当事人代码
        public string CgRecParty3 { get; set; } // 当事人名称
        public string Memo { get; set; }
        public string CgRecParty4 { get; set; }
        public string CgRecParty5 { get; set; } // 处罚类型
        public Nullable<int> CgRecParty6 { get; set; }
        public Nullable<decimal> CgRecParty7 { get; set; } // 处罚金额
        public Nullable<int> CgRecParty8 { get; set; }
        public Nullable<decimal> CgRecParty9 { get; set; } // 没收违法所得
        public Nullable<int> CgRecParty10 { get; set; }
        public string Currency { get; set; }
        public Nullable<decimal> CgRecParty11 { get; set; }
        public string Guid { get; set; }
        public string ITCode2 { get; set; }
        public string CgRecParty12 { get; set; }
        public string CgRecParty13 { get; set; }

        public bool EqualsByPartyInfo(CgRecParty other)
        {
            bool cgRecParty5IsEqual = false;
            if (CgRecParty5 == null && other.CgRecParty5 == null)
            {
                cgRecParty5IsEqual = true;
            }
            else if (CgRecParty5 != null && other.CgRecParty5 != null)
            {
                HashSet<string> thisSet = new HashSet<string>(CgRecParty5.Split(','));
                HashSet<string> otherSet = new HashSet<string>(other.CgRecParty5.Split(','));
                cgRecParty5IsEqual = thisSet.SetEquals(otherSet);
            }
            
            return CgRecParty2 == other.CgRecParty2 && cgRecParty5IsEqual &&
                CgRecParty7 == other.CgRecParty7 && CgRecParty9 == other.CgRecParty9;
        }
    }

    public partial class CgRecEvent_DupRmv
    {
        public int ID { get; set; }
        public string SourceTable { get; set; }
        public int SourceID { get; set; }
        public Nullable<int> EvendCode { get; set; }
        public int IsDuprmv { get; set; }
        public string SourceGuid { get; set; }
    }
}
